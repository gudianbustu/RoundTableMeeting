using System.Text;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>纯内存维护会议中各 Agent 的活动状态、防抖、TTL 衰减与私聊作用域投影。</summary>
public sealed class AgentActivityTracker
{
    /// <summary>正在待命状态值。</summary>
    public const string StandbyState = "standby";
    /// <summary>等待唤醒状态值。</summary>
    public const string AwaitingWakeupState = "awaiting_wakeup";
    /// <summary>正在处理状态值。</summary>
    public const string ProcessingState = "processing";
    /// <summary>正在执行状态值。</summary>
    public const string WorkingState = "working";
    /// <summary>离线状态值。</summary>
    public const string OfflineState = "offline";

    /// <summary>公开作用域。</summary>
    public const string PublicScope = "public";
    /// <summary>私聊作用域。</summary>
    public const string PrivateScope = "private";

    /// <summary>识别唤醒监听模式的请求头名称。</summary>
    public const string ListenModeHeaderName = "X-RoundTable-Listen-Mode";
    /// <summary>唤醒待机模式标识。</summary>
    public const string WakeupListenMode = "wakeup";

    /// <summary>处理态默认提示文案。</summary>
    public const string DefaultProcessingText = "正在处理中…";
    /// <summary>长任务续租默认提示文案。</summary>
    public const string DefaultLongTaskText = "正在处理长任务…";
    /// <summary>附件传输默认提示文案。</summary>
    public const string DefaultAttachmentTransferText = "正在传输附件…";
    /// <summary>长文分片暂存默认提示文案。</summary>
    public const string DefaultStageTextPartText = "正在整理长文…";

    /// <summary>处理态默认生存时间。</summary>
    public static readonly TimeSpan DefaultProcessingTtl = TimeSpan.FromSeconds(90);
    /// <summary>执行态默认生存时间。</summary>
    public static readonly TimeSpan DefaultWorkingTtl = TimeSpan.FromSeconds(180);
    /// <summary>自由讨论可选消息短防抖时长。</summary>
    public static readonly TimeSpan DefaultOptionalDebounce = TimeSpan.FromMilliseconds(1500);
    /// <summary>可选短描述允许的最大 Unicode 标量值（Rune）数量。</summary>
    public const int MaxActivityNoteRunes = 32;

    private readonly IAgentActivityNotifier notifier;
    private readonly TimeProvider timeProvider;
    private readonly TimeSpan optionalDebounce;
    private readonly Dictionary<(Guid MeetingId, Guid ParticipantId), Entry> entries = new();
    private readonly Dictionary<(Guid MeetingId, Guid ParticipantId), long> lastPublicRevisions = new();
    private readonly Dictionary<(Guid MeetingId, Guid ParticipantId), Dictionary<Guid, long>> lastPrivatePeerRevisions = new();
    private readonly object sync = new();
    private readonly HashSet<(Guid MeetingId, Guid ParticipantId)> suppressedTerminationOffline = new();
    private long revisionSequence;

    /// <summary>初始化纯内存 Agent 活动状态跟踪器。</summary>
    /// <param name="notifier">Agent 活动状态通知器。</param>
    /// <param name="timeProvider">提供当前时间的时钟。</param>
    public AgentActivityTracker(IAgentActivityNotifier notifier, TimeProvider timeProvider)
        : this(notifier, timeProvider, DefaultOptionalDebounce)
    {
    }

    internal AgentActivityTracker(IAgentActivityNotifier notifier, TimeProvider timeProvider, TimeSpan optionalDebounce)
    {
        this.notifier = notifier;
        this.timeProvider = timeProvider;
        this.optionalDebounce = optionalDebounce;
    }

    /// <summary>按 Soft-fail 规则规范化可选活动描述（折叠空白与换行、剥离控制字符、按 Rune 截断至最多 32 字符；空串或异常回退默认文案）。</summary>
    /// <param name="activityNote">原始活动描述。</param>
    /// <param name="fallback">为空或异常时的回退文案。</param>
    /// <returns>规范化后的安全活动文案。</returns>
    public static string NormalizeActivityNote(string? activityNote, string fallback = DefaultLongTaskText)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(activityNote)) return fallback;
            var builder = new StringBuilder(Math.Min(activityNote.Length, MaxActivityNoteRunes * 2));
            var pendingSpace = false;
            var runeCount = 0;
            foreach (var rune in activityNote.EnumerateRunes())
            {
                if (Rune.IsWhiteSpace(rune))
                {
                    if (builder.Length > 0) pendingSpace = true;
                    continue;
                }
                if (Rune.IsControl(rune)) continue;
                if (pendingSpace)
                {
                    if (runeCount + 1 >= MaxActivityNoteRunes) break;
                    builder.Append(' ');
                    runeCount++;
                    pendingSpace = false;
                }
                if (runeCount >= MaxActivityNoteRunes) break;
                builder.Append(rune.ToString());
                runeCount++;
            }
            return builder.Length == 0 ? fallback : builder.ToString();
        }
        catch
        {
            return fallback;
        }
    }

    /// <summary>根据监听模式解析基线状态（standby 或 awaiting_wakeup）。</summary>
    /// <param name="listenMode">监听模式字符串。</param>
    /// <returns>解析后的基线状态。</returns>
    public static string ResolveBaselineState(string? listenMode)
        => string.Equals(listenMode?.Trim(), WakeupListenMode, StringComparison.OrdinalIgnoreCase)
            ? AwaitingWakeupState
            : StandbyState;

    /// <summary>在入会或重连时设置基线状态；若当前未处于处理或执行态则同步置为基线态。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="listenMode">可选监听模式（如 wakeup）。</param>
    /// <param name="minimumRevision">需要保证严格大于的最小修订号。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    public async Task EnterBaselineAsync(Guid meetingId, Guid participantId, string? listenMode = null, long? minimumRevision = null, CancellationToken cancellationToken = default)
    {
        ActivityNotification? notification = null;
        var baseline = ResolveBaselineState(listenMode);
        lock (sync)
        {
            if (minimumRevision.HasValue && minimumRevision.Value > revisionSequence)
                revisionSequence = minimumRevision.Value;

            var now = timeProvider.GetUtcNow();
            if (!entries.TryGetValue((meetingId, participantId), out var entry))
            {
                entry = CreateEntry(meetingId, participantId, baseline, now, minimumRevision);
                entries[(meetingId, participantId)] = entry;
                notification = BuildInitialEntryNotification(entry);
            }
            else if (IsActiveWork(entry, now))
            {
                entry.BaselineState = baseline;
            }
            else if (entry.State != baseline || entry.BaselineState != baseline || entry.Scope is not null || entry.PeerParticipantId.HasValue || entry.ActivityText is not null || entry.ExpiresAtUtc.HasValue)
            {
                entry.BaselineState = baseline;
                notification = TransitionToBaseline(entry, now, minimumRevision);
            }
        }
        if (notification is { } item) await PublishSafeAsync(item, cancellationToken);
    }

    /// <summary>进入等待消息状态（取消未触发的可选消息防抖，空闲或处理态回落至基线态）。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="listenMode">可选监听模式（如 wakeup）。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    public async Task EnterWaitAsync(Guid meetingId, Guid participantId, string? listenMode = null, CancellationToken cancellationToken = default)
    {
        ActivityNotification? notification = null;
        var baseline = ResolveBaselineState(listenMode);
        lock (sync)
        {
            var now = timeProvider.GetUtcNow();
            if (!entries.TryGetValue((meetingId, participantId), out var entry))
            {
                entry = CreateEntry(meetingId, participantId, baseline, now);
                entries[(meetingId, participantId)] = entry;
                notification = BuildInitialEntryNotification(entry);
            }
            else
            {
                CancelDebounce(entry);
                entry.BaselineState = baseline;
                if (entry.State == WorkingState && entry.ExpiresAtUtc > now)
                {
                    // 保持长任务执行态不被外层等待轮询意外覆盖。
                }
                else if (entry.State != baseline || entry.Scope is not null || entry.PeerParticipantId.HasValue || entry.ActivityText is not null || entry.ExpiresAtUtc.HasValue)
                {
                    notification = TransitionToBaseline(entry, now);
                }
            }
        }
        if (notification is { } item) await PublishSafeAsync(item, cancellationToken);
    }

    /// <summary>在向 Agent 交付消息后推断是否进入处理态（自由讨论可选消息走 1.5 秒防抖）。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="messages">本次交付的消息集合。</param>
    /// <param name="listenMode">可选监听模式。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    public async Task OnMessagesDeliveredAsync(Guid meetingId, Guid participantId, IEnumerable<MessageDto> messages, string? listenMode = null, CancellationToken cancellationToken = default)
    {
        MessageDto? nonOptional = null;
        MessageDto? optional = null;
        foreach (var message in messages)
        {
            if (!message.IsForAgent(participantId)) continue;
            if (!message.OptionalAgentResponse) nonOptional = message;
            else optional = message;
        }
        var target = nonOptional ?? optional;
        if (target is null) return;

        var isOptional = nonOptional is null && target.OptionalAgentResponse;
        var isPrivate = string.Equals(target.Visibility, PrivateScope, StringComparison.Ordinal);
        var scope = isPrivate ? PrivateScope : PublicScope;
        Guid? peerId = isPrivate ? target.Author.ParticipantId : null;

        ActivityNotification? notification = null;
        CancellationTokenSource? debounceCts = null;
        long debounceGen = 0;

        lock (sync)
        {
            var now = timeProvider.GetUtcNow();
            if (!entries.TryGetValue((meetingId, participantId), out var entry))
            {
                var baseline = ResolveBaselineState(listenMode);
                entry = CreateEntry(meetingId, participantId, baseline, now);
                entries[(meetingId, participantId)] = entry;
            }
            else if (listenMode is not null)
            {
                entry.BaselineState = ResolveBaselineState(listenMode);
            }

            if (entry.State == WorkingState && entry.ExpiresAtUtc > now && entry.ActiveMessageId == target.MessageId)
                return;

            if (isOptional)
            {
                if (entry.State == ProcessingState && entry.ExpiresAtUtc > now && entry.ActiveMessageId == target.MessageId)
                    return;

                CancelDebounce(entry);
                debounceCts = new CancellationTokenSource();
                debounceGen = ++entry.PendingDebounceGeneration;
                entry.PendingDebounce = debounceCts;
            }
            else
            {
                CancelDebounce(entry);
                entry.State = ProcessingState;
                entry.Scope = scope;
                entry.PeerParticipantId = peerId;
                entry.ActivityText = DefaultProcessingText;
                entry.ActiveMessageId = target.MessageId;
                entry.ChangedAt = now;
                entry.ExpiresAtUtc = now + DefaultProcessingTtl;
                entry.Revision = NextRevision();
                if (isPrivate && peerId.HasValue)
                {
                    entry.RecordPrivatePeer(peerId.Value, entry.Revision);
                    SyncPrivatePeers(entry);
                    notification = new(ToDto(entry), new HashSet<Guid> { participantId, peerId.Value }, null);
                }
                else
                {
                    notification = BuildPublicNotification(entry, ToDto(entry));
                }
            }
        }

        if (debounceCts is not null)
        {
            _ = RunDebounceAsync(meetingId, participantId, target.MessageId, debounceGen, debounceCts);
            return;
        }
        if (notification is { } item) await PublishSafeAsync(item, cancellationToken);
    }

    /// <summary>在调用续租或长耗时动作类工具时进入或刷新执行态（working）。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="activityNote">可选自定义短描述。</param>
    /// <param name="defaultText">未传描述时的默认提示文案。</param>
    /// <param name="listenMode">可选监听模式（用于识别唤醒守护心跳）。</param>
    /// <param name="isLeaseRenew">是否来自 renew_agent_lease 续租调用。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    public async Task EnterWorkingAsync(Guid meetingId, Guid participantId, string? activityNote, string defaultText, string? listenMode = null, bool isLeaseRenew = false, CancellationToken cancellationToken = default)
    {
        ActivityNotification? notification = null;
        var baseline = ResolveBaselineState(listenMode);
        var hasExplicitNote = !string.IsNullOrEmpty(NormalizeActivityNote(activityNote, string.Empty));

        lock (sync)
        {
            var now = timeProvider.GetUtcNow();
            if (!entries.TryGetValue((meetingId, participantId), out var entry))
            {
                entry = CreateEntry(meetingId, participantId, baseline, now);
                entries[(meetingId, participantId)] = entry;
                if (isLeaseRenew && !hasExplicitNote)
                {
                    // 空闲态且未显式传入 activityNote 时仅保活连接，不误推入 working。
                    return;
                }
            }

            var isActive = IsActiveWork(entry, now);
            if (isLeaseRenew && !isActive && !hasExplicitNote)
            {
                if (listenMode is not null && (entry.State != baseline || entry.BaselineState != baseline))
                {
                    CancelDebounce(entry);
                    entry.BaselineState = baseline;
                    notification = TransitionToBaseline(entry, now);
                }
                else
                {
                    return;
                }
            }
            else
            {
                CancelDebounce(entry);
                if (listenMode is not null) entry.BaselineState = baseline;
                var preservePrivate = isActive
                    && string.Equals(entry.Scope, PrivateScope, StringComparison.Ordinal)
                    && entry.PeerParticipantId.HasValue;
                if (!preservePrivate)
                {
                    entry.Scope = PublicScope;
                    entry.PeerParticipantId = null;
                }
                entry.State = WorkingState;
                entry.ActivityText = NormalizeActivityNote(activityNote, defaultText);
                entry.ChangedAt = now;
                entry.ExpiresAtUtc = now + DefaultWorkingTtl;
                entry.Revision = NextRevision();
                if (preservePrivate && entry.PeerParticipantId is Guid peerId)
                {
                    entry.RecordPrivatePeer(peerId, entry.Revision);
                    SyncPrivatePeers(entry);
                    notification = new(ToDto(entry), new HashSet<Guid> { participantId, peerId }, null);
                }
                else
                {
                    notification = BuildPublicNotification(entry, ToDto(entry));
                }
            }
        }

        if (notification is { } item) await PublishSafeAsync(item, cancellationToken);
    }

    /// <summary>在发送消息、回复或跳过后清空文案与私聊作用域并回落至基线态。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    public async Task ReturnToBaselineAsync(Guid meetingId, Guid participantId, CancellationToken cancellationToken = default)
    {
        ActivityNotification? notification = null;
        lock (sync)
        {
            var now = timeProvider.GetUtcNow();
            if (!entries.TryGetValue((meetingId, participantId), out var entry))
            {
                entry = CreateEntry(meetingId, participantId, StandbyState, now);
                entries[(meetingId, participantId)] = entry;
                notification = BuildInitialEntryNotification(entry);
            }
            else
            {
                CancelDebounce(entry);
                if (entry.State != entry.BaselineState || entry.Scope is not null || entry.PeerParticipantId.HasValue || entry.ActivityText is not null || entry.ExpiresAtUtc.HasValue)
                {
                    notification = TransitionToBaseline(entry, now);
                }
            }
        }
        if (notification is { } item) await PublishSafeAsync(item, cancellationToken);
    }

    /// <summary>在断开连接、退会或租约过期无唤醒通道时标记为离线并清除内存记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="onlyIfNoWakeupChannel">为 true 时仅在无唤醒通道（BaselineState != awaiting_wakeup）时转离线。</param>
    /// <param name="minimumRevision">需要保证严格大于的最小修订号。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    public async Task MarkOfflineAsync(Guid meetingId, Guid participantId, bool onlyIfNoWakeupChannel = false, long? minimumRevision = null, CancellationToken cancellationToken = default)
    {
        ActivityNotification? notification = null;
        lock (sync)
        {
            if (minimumRevision.HasValue && minimumRevision.Value > revisionSequence)
                revisionSequence = minimumRevision.Value;

            if (!entries.TryGetValue((meetingId, participantId), out var entry))
                return;

            if (onlyIfNoWakeupChannel && entry.BaselineState == AwaitingWakeupState)
                return;

            CancelDebounce(entry);
            entries.Remove((meetingId, participantId));
            notification = BuildOfflineNotification(entry, timeProvider.GetUtcNow(), minimumRevision);
        }
        if (notification is { } item) await PublishSafeAsync(item, cancellationToken);
    }

    /// <summary>在已知调用方将在释放锁后立即执行 MarkOfflineAsync 时，临时抑制 TerminateParticipantAsync 重复发布离线事件。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <returns>释放时恢复默认行为的句柄。</returns>
    public IDisposable SuppressTerminationOffline(Guid meetingId, Guid participantId)
    {
        lock (sync) suppressedTerminationOffline.Add((meetingId, participantId));
        return new TerminationSuppressionScope(this, meetingId, participantId);
    }

    /// <summary>同步移除参会者内存活动记录并生成离线事件（供持有互斥锁的路径在释放锁后或直接通过 Hub 广播）。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <returns>若存在活跃记录则返回生成的离线推送指令；否则返回 null。</returns>
    internal ActivityNotification? TryMarkOfflineLocalNotification(Guid meetingId, Guid participantId)
    {
        lock (sync)
        {
            if (suppressedTerminationOffline.Contains((meetingId, participantId)))
                return null;
            if (!entries.TryGetValue((meetingId, participantId), out var entry))
                return null;
            CancelDebounce(entry);
            entries.Remove((meetingId, participantId));
            return BuildOfflineNotification(entry, timeProvider.GetUtcNow());
        }
    }

    /// <summary>同步移除参会者内存活动记录并生成离线事件 DTO（供持有互斥锁的路径在释放锁后或直接通过 Hub 广播）。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <returns>若存在活跃记录则返回生成的离线事件；否则返回 null。</returns>
    public AgentActivityDto? TryMarkOfflineLocal(Guid meetingId, Guid participantId)
        => TryMarkOfflineLocalNotification(meetingId, participantId)?.Dto;

    /// <summary>扫描已到达 TTL 的处理态/执行态记录，自动回落至基线态并发布变更。</summary>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    public async Task ExpireAsync(CancellationToken cancellationToken = default)
    {
        List<ActivityNotification>? expired = null;
        lock (sync)
        {
            var now = timeProvider.GetUtcNow();
            foreach (var entry in entries.Values)
            {
                if (entry.State is ProcessingState or WorkingState && entry.ExpiresAtUtc <= now)
                {
                    expired ??= new List<ActivityNotification>();
                    expired.Add(TransitionToBaseline(entry, now));
                }
            }
        }
        if (expired is null) return;
        foreach (var item in expired)
            await PublishSafeAsync(item, cancellationToken);
    }

    /// <summary>获取面向指定订阅者视角投影的活动状态快照，对第三方隐藏与他人私聊触发的活动及修订跳变。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="viewerParticipantId">当前订阅者的参会者标识。</param>
    /// <returns>该订阅者有权可见的 Agent 活动快照列表。</returns>
    public IReadOnlyList<AgentActivityDto> GetSnapshot(Guid meetingId, Guid viewerParticipantId)
    {
        lock (sync)
        {
            var now = timeProvider.GetUtcNow();
            var list = new List<AgentActivityDto>();
            foreach (var entry in entries.Values)
            {
                if (entry.MeetingId != meetingId || entry.State == OfflineState) continue;
                var expired = entry.State is ProcessingState or WorkingState && entry.ExpiresAtUtc <= now;
                if (!expired && entry.State is ProcessingState or WorkingState)
                {
                    if (string.Equals(entry.Scope, PrivateScope, StringComparison.Ordinal))
                    {
                        if (viewerParticipantId == entry.ParticipantId || viewerParticipantId == entry.PeerParticipantId)
                            list.Add(ToDto(entry));
                        else if (entry.TryGetPrivatePeerRevision(viewerParticipantId, out var peerRev))
                            list.Add(ToPublicBaselineDto(entry) with { Revision = peerRev });
                        else
                            list.Add(ToPublicBaselineDto(entry));
                    }
                    else
                    {
                        if (viewerParticipantId == entry.ParticipantId)
                            list.Add(ToDto(entry));
                        else if (entry.TryGetPrivatePeerRevision(viewerParticipantId, out var peerRev))
                            list.Add(ToDto(entry) with { Revision = peerRev });
                        else
                            list.Add(ToDto(entry) with { Revision = entry.PublicRevision });
                    }
                    continue;
                }

                if (expired && string.Equals(entry.Scope, PrivateScope, StringComparison.Ordinal))
                {
                    if (viewerParticipantId == entry.ParticipantId || viewerParticipantId == entry.PeerParticipantId)
                    {
                        list.Add(new AgentActivityDto(entry.MeetingId, entry.ParticipantId, entry.BaselineState, null, null, entry.ChangedAt)
                        {
                            Revision = entry.Revision
                        });
                    }
                    else if (entry.TryGetPrivatePeerRevision(viewerParticipantId, out var peerRev))
                    {
                        list.Add(ToPublicBaselineDto(entry) with { Revision = peerRev });
                    }
                    else
                    {
                        list.Add(ToPublicBaselineDto(entry));
                    }
                    continue;
                }

                if (viewerParticipantId == entry.ParticipantId)
                {
                    list.Add(new AgentActivityDto(entry.MeetingId, entry.ParticipantId, entry.BaselineState, null, null, entry.ChangedAt)
                    {
                        Revision = entry.Revision
                    });
                    continue;
                }

                if (entry.TryGetPrivatePeerRevision(viewerParticipantId, out var baselinePeerRev))
                {
                    list.Add(new AgentActivityDto(entry.MeetingId, entry.ParticipantId, entry.PublicBaselineState, null, null,
                        entry.LastPrivatePeerId == viewerParticipantId ? entry.ChangedAt : entry.PublicChangedAt)
                    {
                        Revision = baselinePeerRev
                    });
                    continue;
                }

                list.Add(expired
                    ? new AgentActivityDto(entry.MeetingId, entry.ParticipantId, entry.BaselineState, null, null, entry.ChangedAt)
                    {
                        Revision = entry.PublicRevision
                    }
                    : ToPublicBaselineDto(entry));
            }
            return list;
        }
    }

    /// <summary>在会议删除后移除该会议的所有内存活动记录并取消待定防抖。</summary>
    /// <param name="meetingId">会议标识。</param>
    public void RemoveMeeting(Guid meetingId)
    {
        lock (sync)
        {
            foreach (var key in entries.Keys.Where(k => k.MeetingId == meetingId).ToArray())
            {
                if (entries.Remove(key, out var entry)) CancelDebounce(entry);
            }
            foreach (var key in lastPublicRevisions.Keys.Where(k => k.MeetingId == meetingId).ToArray())
                lastPublicRevisions.Remove(key);
            foreach (var key in lastPrivatePeerRevisions.Keys.Where(k => k.MeetingId == meetingId).ToArray())
                lastPrivatePeerRevisions.Remove(key);
        }
    }

    private async Task RunDebounceAsync(Guid meetingId, Guid participantId, Guid messageId, long generation, CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(optionalDebounce, timeProvider, cts.Token);
            ActivityNotification? notification = null;
            lock (sync)
            {
                if (cts.IsCancellationRequested || !entries.TryGetValue((meetingId, participantId), out var entry)) return;
                if (!ReferenceEquals(entry.PendingDebounce, cts) || entry.PendingDebounceGeneration != generation) return;
                entry.PendingDebounce = null;
                if (entry.State == OfflineState) return;
                var now = timeProvider.GetUtcNow();
                entry.State = ProcessingState;
                entry.Scope = PublicScope;
                entry.PeerParticipantId = null;
                entry.ActivityText = DefaultProcessingText;
                entry.ActiveMessageId = messageId;
                entry.ChangedAt = now;
                entry.ExpiresAtUtc = now + DefaultProcessingTtl;
                entry.Revision = NextRevision();
                notification = BuildPublicNotification(entry, ToDto(entry));
            }
            if (notification is { } item) await PublishSafeAsync(item, CancellationToken.None);
        }
        catch (OperationCanceledException) { }
        catch { }
        finally
        {
            lock (sync)
            {
                if (entries.TryGetValue((meetingId, participantId), out var entry) && ReferenceEquals(entry.PendingDebounce, cts))
                    entry.PendingDebounce = null;
            }
            cts.Dispose();
        }
    }

    private async Task PublishSafeAsync(ActivityNotification notification, CancellationToken cancellationToken)
    {
        try
        {
            if (notification.PrivateDto is { } privateDto && notification.TargetParticipants is { Count: > 0 } dualPeers)
                await notifier.NotifyPublicAndPrivateAsync(notification.Dto, privateDto, dualPeers, cancellationToken);
            else if (notification.TargetParticipants is { Count: > 0 } participants)
                await notifier.NotifyParticipantsAsync(notification.Dto, participants, cancellationToken);
            else
                await notifier.NotifyAsync(notification.Dto, notifyPresence: false, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch { }
    }

    private Entry CreateEntry(Guid meetingId, Guid participantId, string baselineState, DateTimeOffset now, long? minimumRevision = null)
    {
        var key = (meetingId, participantId);
        lastPublicRevisions.TryGetValue(key, out var priorPublicRevision);
        lastPrivatePeerRevisions.TryGetValue(key, out var savedPeers);
        long maxPeerRevision = 0;
        if (savedPeers is { Count: > 0 })
        {
            foreach (var rev in savedPeers.Values)
            {
                if (rev > maxPeerRevision) maxPeerRevision = rev;
            }
        }
        var publicRevision = Math.Max(priorPublicRevision, minimumRevision ?? 0) + 1;
        lastPublicRevisions[key] = publicRevision;
        var minInternalFloor = Math.Max(Math.Max(publicRevision - 1, maxPeerRevision), minimumRevision ?? 0);
        var internalRevision = NextRevision(minInternalFloor);
        var entry = new Entry(meetingId, participantId, baselineState, baselineState, internalRevision, publicRevision, now);
        if (savedPeers is { Count: > 0 })
            entry.RestorePrivatePeers(savedPeers);
        return entry;
    }

    private ActivityNotification BuildInitialEntryNotification(Entry entry)
    {
        var internalDto = ToDto(entry);
        var publicDto = internalDto with { Revision = entry.PublicRevision };
        if (entry.PrivatePeerRevisions is { Count: > 0 } peers)
        {
            var targets = new HashSet<Guid>(peers.Keys) { entry.ParticipantId };
            foreach (var peerId in peers.Keys.ToArray())
                peers[peerId] = entry.Revision;
            SyncPrivatePeers(entry);
            return new(publicDto, targets, internalDto);
        }
        return new(publicDto, null, null);
    }

    private ActivityNotification TransitionToBaseline(Entry entry, DateTimeOffset now, long? minimumRevision = null)
    {
        var wasPrivate = string.Equals(entry.Scope, PrivateScope, StringComparison.Ordinal);
        var previousPeerId = entry.PeerParticipantId;
        var publicBaselineChanged = !string.Equals(entry.BaselineState, entry.PublicBaselineState, StringComparison.Ordinal);

        entry.State = entry.BaselineState;
        entry.Scope = null;
        entry.PeerParticipantId = null;
        entry.ActivityText = null;
        entry.ExpiresAtUtc = null;
        entry.ActiveMessageId = null;
        entry.ChangedAt = now;
        entry.Revision = NextRevision(minimumRevision);

        var dto = ToDto(entry);
        if (wasPrivate && previousPeerId.HasValue && !publicBaselineChanged)
        {
            entry.RecordPrivatePeer(previousPeerId.Value, entry.Revision);
            SyncPrivatePeers(entry);
            return new(dto, new HashSet<Guid> { entry.ParticipantId, previousPeerId.Value }, null);
        }

        return BuildPublicNotification(entry, dto, minimumRevision);
    }

    private ActivityNotification BuildPublicNotification(Entry entry, AgentActivityDto internalDto, long? minimumRevision = null)
    {
        entry.PublicBaselineState = entry.BaselineState;
        entry.PublicRevision = Math.Max(entry.PublicRevision, minimumRevision ?? 0) + 1;
        entry.PublicChangedAt = entry.ChangedAt;
        entry.LastPrivatePeerId = null;
        lastPublicRevisions[(entry.MeetingId, entry.ParticipantId)] = entry.PublicRevision;
        if (entry.Revision < entry.PublicRevision)
        {
            entry.Revision = NextRevision(entry.PublicRevision - 1);
            internalDto = internalDto with { Revision = entry.Revision };
        }

        var publicDto = internalDto with { Revision = entry.PublicRevision };
        if (entry.PrivatePeerRevisions is { Count: > 0 } peers)
        {
            var targets = new HashSet<Guid>(peers.Keys) { entry.ParticipantId };
            foreach (var peerId in peers.Keys.ToArray())
                peers[peerId] = entry.Revision;
            SyncPrivatePeers(entry);
            return new(publicDto, targets, internalDto);
        }
        return new(publicDto, null, null);
    }

    private ActivityNotification BuildOfflineNotification(Entry entry, DateTimeOffset now, long? minimumRevision = null)
    {
        var key = (entry.MeetingId, entry.ParticipantId);
        var publicRevision = Math.Max(entry.PublicRevision, minimumRevision ?? 0) + 1;
        lastPublicRevisions[key] = publicRevision;
        long maxPeerRevision = 0;
        if (entry.PrivatePeerRevisions is { Count: > 0 } existingPeers)
        {
            foreach (var rev in existingPeers.Values)
            {
                if (rev > maxPeerRevision) maxPeerRevision = rev;
            }
        }
        var internalRevision = NextRevision(Math.Max(Math.Max(publicRevision - 1, maxPeerRevision), minimumRevision ?? 0));

        var publicDto = new AgentActivityDto(entry.MeetingId, entry.ParticipantId, OfflineState, null, null, now)
        {
            Revision = publicRevision
        };
        if (entry.PrivatePeerRevisions is { Count: > 0 } peers)
        {
            var targets = new HashSet<Guid>(peers.Keys) { entry.ParticipantId };
            foreach (var peerId in peers.Keys.ToArray())
                peers[peerId] = internalRevision;
            SyncPrivatePeers(entry);
            var privateDto = publicDto with { Revision = internalRevision };
            return new(publicDto, targets, privateDto);
        }
        return new(publicDto, null, null);
    }

    private void SyncPrivatePeers(Entry entry)
    {
        if (entry.PrivatePeerRevisions is not { Count: > 0 } peers) return;
        lastPrivatePeerRevisions[(entry.MeetingId, entry.ParticipantId)] = new Dictionary<Guid, long>(peers);
    }

    private long NextRevision(long? minimumRevision = null)
    {
        var next = Math.Max(revisionSequence, minimumRevision ?? 0) + 1;
        revisionSequence = next;
        return next;
    }

    private static bool IsActiveWork(Entry entry, DateTimeOffset now)
        => entry.State is ProcessingState or WorkingState && entry.ExpiresAtUtc > now;

    private static void CancelDebounce(Entry entry)
    {
        if (entry.PendingDebounce is null) return;
        var cts = entry.PendingDebounce;
        entry.PendingDebounce = null;
        entry.PendingDebounceGeneration++;
        try { cts.Cancel(); }
        catch { }
    }

    private static AgentActivityDto ToDto(Entry entry)
        => new(entry.MeetingId, entry.ParticipantId, entry.State, null, null, entry.ChangedAt)
        {
            Revision = entry.Revision,
            Scope = entry.Scope,
            PeerParticipantId = entry.PeerParticipantId,
            ActivityText = entry.ActivityText,
            ExpiresAt = entry.ExpiresAtUtc
        };

    private static AgentActivityDto ToPublicBaselineDto(Entry entry)
        => new(entry.MeetingId, entry.ParticipantId, entry.PublicBaselineState, null, null, entry.PublicChangedAt)
        {
            Revision = entry.PublicRevision
        };

    internal readonly record struct ActivityNotification(AgentActivityDto Dto, IReadOnlySet<Guid>? TargetParticipants, AgentActivityDto? PrivateDto);

    private sealed class Entry(Guid meetingId, Guid participantId, string state, string baselineState, long revision, long publicRevision, DateTimeOffset changedAt)
    {
        public Guid MeetingId { get; } = meetingId;
        public Guid ParticipantId { get; } = participantId;
        public string State { get; set; } = state;
        public string BaselineState { get; set; } = baselineState;
        public string PublicBaselineState { get; set; } = baselineState;
        public string? Scope { get; set; }
        public Guid? PeerParticipantId { get; set; }
        public Guid? LastPrivatePeerId { get; set; }
        public Dictionary<Guid, long>? PrivatePeerRevisions { get; private set; }
        public string? ActivityText { get; set; }
        public long Revision { get; set; } = revision;
        public long PublicRevision { get; set; } = publicRevision;
        public DateTimeOffset ChangedAt { get; set; } = changedAt;
        public DateTimeOffset PublicChangedAt { get; set; } = changedAt;
        public DateTimeOffset? ExpiresAtUtc { get; set; }
        public Guid? ActiveMessageId { get; set; }
        public CancellationTokenSource? PendingDebounce { get; set; }
        public long PendingDebounceGeneration { get; set; }

        public void RecordPrivatePeer(Guid peerId, long seenRevision)
        {
            LastPrivatePeerId = peerId;
            PrivatePeerRevisions ??= new Dictionary<Guid, long>();
            PrivatePeerRevisions[peerId] = seenRevision;
        }

        public void RestorePrivatePeers(Dictionary<Guid, long> savedPeers)
        {
            PrivatePeerRevisions = new Dictionary<Guid, long>(savedPeers);
        }

        public bool TryGetPrivatePeerRevision(Guid viewerParticipantId, out long seenRevision)
        {
            if (PrivatePeerRevisions is not null)
                return PrivatePeerRevisions.TryGetValue(viewerParticipantId, out seenRevision);
            seenRevision = 0;
            return false;
        }
    }

    private sealed class TerminationSuppressionScope(AgentActivityTracker owner, Guid meetingId, Guid participantId) : IDisposable
    {
        private int disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            lock (owner.sync) owner.suppressedTerminationOffline.Remove((meetingId, participantId));
        }
    }
}
