using RoundTableMeeting.Abstraction.Contracts.EventBus;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.AgentCollaboration;

// One stable adapter per invitation identity. HTTP/MCP sessions may be replaced by the host.
/// <summary>单个房间的 MCP 参会和消息操作。</summary>
public sealed class SimpleMeetingTools
{
    private static readonly SemaphoreSlim[] Gates = Enumerable.Range(0, 128).Select(_ => new SemaphoreSlim(1)).ToArray();
    private readonly IServiceScopeFactory scopes;
    private readonly string code, name, owner;
    private readonly string memberDirectory;
    private readonly string avatarUrl;
    private readonly string? address;
    private readonly Guid? roomParticipantId;
    private readonly Guid? inviterUserId;
    internal Guid? AdmittedParticipantId { get; private set; }
    private readonly long? roomEpoch;
    internal long AdmissionEpoch { get; private set; }
    private readonly SemaphoreSlim gate;

    private sealed class State
    {
        public string? Owner { get; set; }
        public Guid? PinnedParticipantId { get; set; }
        public Guid Binding { get; set; }
        public Guid Connection { get; set; }
        public DateTimeOffset RenewAfter { get; set; }
        public Guid? Pending { get; set; }
        public Guid? OfferedToPlugin { get; set; }
        public Guid? AcceptedByPlugin { get; set; }
        public Guid[] PendingEventIds { get; set; } = [];
        public Guid[] AcknowledgeEventIds { get; set; } = [];
        public bool PendingGroupReplyRequired { get; set; }
        public bool PendingOptional { get; set; }
        public Guid Submission { get; set; }
        public string? Decision { get; set; }
        public Guid? LastInterrupted { get; set; }
        public Guid? LastHandled { get; set; }
        public string? LastDecision { get; set; }
        public Guid? Leaving { get; set; }
        public long RemovalEpoch { get; set; }
        public bool Left { get; set; }
    }

    internal SimpleMeetingTools(IServiceScopeFactory scopes, string databaseDirectory, string? address, string code, string name, Guid sessionId, long? roomEpoch, string avatarUrl, Guid? roomParticipantId = null, Guid? inviterUserId = null)
    {
        this.roomEpoch = roomEpoch;
        this.inviterUserId = inviterUserId;
        this.avatarUrl = avatarUrl;
        this.roomParticipantId = roomParticipantId;
        this.scopes = scopes;
        this.address = address;
        owner = Convert.ToHexString(SHA256.HashData(sessionId.ToByteArray()));
        this.code = code;
        this.name = name;
        // Renames can join two nickname paths to one checkpoint. Serialize checkpoint resolution per meeting.
        gate = Gates[SHA256.HashData(Encoding.UTF8.GetBytes(code))[0] % Gates.Length];
        var inbox = Path.Combine(databaseDirectory, "mcp-inbox");
        memberDirectory = Path.Combine(inbox, "signed-members");
    }

    /// <summary>配置会话使用的 MCP 工具与序列化选项。</summary>
    /// <param name="http">当前请求的 HTTP 上下文。</param>
    /// <param name="options">MCP服务端配置项。</param>
    /// <param name="json">用于序列化工具数据的 JSON 选项。</param>
    public static void Configure(HttpContext http, McpServerOptions options, JsonSerializerOptions json)
    {
        var instance = MultiMeetingTools.ForRequest(http);
        // Each HTTP session binds its own room tools alongside the registered connection tools.
        options.ToolCollection = new();
        foreach (var tool in http.RequestServices.GetServices<McpServerTool>())
            options.ToolCollection.Add(tool);
        foreach (var method in instance.GetType().GetMethods().Where(m => m.IsDefined(typeof(McpServerToolAttribute))))
            options.ToolCollection.Add(McpServerTool.Create(method, instance, new() { SerializerOptions = json }));
    }

    private string MemberCheckpoint(Guid id) => Path.Combine(memberDirectory, id.ToString("N") + ".json");

    private static void WriteAtomically(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, data);
        File.Move(temp, path, true);
    }

    private void Save(State state) => WriteAtomically(MemberCheckpoint(state.PinnedParticipantId ?? throw new InvalidOperationException("Missing participant identity.")),
        JsonSerializer.SerializeToUtf8Bytes(state));


    private async Task<string?> ResolveCheckpoint(IServiceProvider services, CancellationToken ct)
    {
        if (!Directory.Exists(memberDirectory)) return null;
        if (roomParticipantId is Guid memberId) return MemberCheckpoint(memberId);
        var meeting = await services.GetRequiredService<IMeetingRepository>().FindActiveByCodeAsync(Guid.Parse(code), ct);
        if (meeting is null) return null;
        var participant = await services.GetRequiredService<IMeetingParticipantRepository>()
            .FindByNormalizedNameAsync(meeting.ID, name.ToUpperInvariant(), ct);
        return participant is not null && File.Exists(MemberCheckpoint(participant.ID)) ? MemberCheckpoint(participant.ID) : null;
    }

    private async Task<T> Locked<T>(Func<State, IServiceProvider, Task<T>> work, CancellationToken ct, bool invited = false, bool confirmingLeave = false)
    {
        await gate.WaitAsync(ct);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var path = await ResolveCheckpoint(scope.ServiceProvider, ct);
            var state = File.Exists(path) ? JsonSerializer.Deserialize<State>(await File.ReadAllBytesAsync(path, ct))! : new State();
            if (state.Owner is not null && state.Owner != owner)
            {
                if (!invited) throw new McpOperationException("invitation_changed");
                // A fresh invitation must pass the ordinary offline-only reconnect check.
                state.Connection = Guid.Empty;
            }
            var services = scope.ServiceProvider;
            var meeting = await services.GetRequiredService<IMeetingRepository>().FindActiveByCodeAsync(Guid.Parse(code), ct);
            if (meeting is not null)
            {
                var members = services.GetRequiredService<IMeetingParticipantRepository>();
                var participant = state.PinnedParticipantId is Guid pinned
                    ? (await members.ListAsync(meeting.ID, ct)).SingleOrDefault(p => p.ID == pinned)
                    : await members.FindByNormalizedNameAsync(meeting.ID, name.ToUpperInvariant(), ct);
                if (invited && participant is not null && participant.InviterUserId != inviterUserId
                    && !(participant.InviterUserId is null && inviterUserId == meeting.CreatorUserId))
                    throw new McpOperationException("inviter_mismatch");
                var epoch = participant?.RemovalEpoch ?? 0;
                // 只有执行过本次退会的旧句柄能重取回执；再次入会后所有旧句柄失效。
                var retryingLeave = confirmingLeave && participant?.MembershipState == MeetingMembershipState.Left
                    && (state.Left || state.Leaving.HasValue) && roomEpoch == state.RemovalEpoch && epoch == state.RemovalEpoch + 1;
                if (!invited && !retryingLeave && (state.RemovalEpoch != epoch || roomEpoch.HasValue && roomEpoch != epoch))
                    throw new McpOperationException("membership_left");
                if (invited && participant is not null && state.RemovalEpoch != epoch)
                {
                    state = new State
                    {
                        PinnedParticipantId = state.PinnedParticipantId,
                        RemovalEpoch = epoch
                    };
                }
                AdmissionEpoch = epoch;
            }
            state.Owner = owner;
            var result = await work(state, scope.ServiceProvider);
            if (invited && state.PinnedParticipantId is Guid id)
            {
                AdmittedParticipantId = id;
            }
            return result;
        }
        catch (McpOperationException e) { throw new ModelContextProtocol.McpException(e.Message); }
        catch (AttachmentOperationException e) { throw new ModelContextProtocol.McpException(e.Code); }
        finally { gate.Release(); }
    }

    private static McpTransportSessionKey Key(State state) => McpTransportSessionKey.FromDigest(state.Binding.ToByteArray());

    private static string? ResolveListenMode(IServiceProvider sp, string? explicitMode = null)
        => explicitMode ?? sp.GetService<IHttpContextAccessor>()?.HttpContext?.Request.Headers[AgentActivityTracker.ListenModeHeaderName].FirstOrDefault();

    private async Task Connect(State s, IServiceProvider sp, CancellationToken ct, bool resumeOnly = false, string? listenMode = null)
    {
        var service = sp.GetRequiredService<CurrentMcpSessionService>();
        if (resumeOnly && s.Connection == Guid.Empty) throw new McpOperationException("connection_unavailable");
        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
        if (s.Connection != Guid.Empty)
        {
            var registry = sp.GetRequiredService<IAgentConnectionRegistry>();
            if (registry.TryGetRegistration(Key(s), out var registered) && registered.ConnectionSessionId == s.Connection
                && registry.IsRegistered(registered.MeetingId, registered.ParticipantId, s.Connection, registered.TransportBinding))
            {
                if (now < s.RenewAfter) return;
                try
                {
                    await service.ExecuteAsync(Key(s), s.Connection, service.RenewAsync, ct);
                    s.RenewAfter = now.AddMinutes(1);
                    Save(s);
                    return;
                }
                catch (McpOperationException e) when (e.Message is "connection_unavailable" or "connection_expired_reconnect") { }
            }
        }
        // Use the fenced reconnect path. An existing online participant is never taken over.
        var binding = Guid.NewGuid();
        var key = McpTransportSessionKey.FromDigest(binding.ToByteArray());
        var currentName = name;
        if (s.PinnedParticipantId is Guid stableId)
        {
            var meeting = await sp.GetRequiredService<IMeetingRepository>().FindActiveByCodeAsync(Guid.Parse(code), ct)
                ?? throw new McpOperationException("meeting_not_found");
            var member = (await sp.GetRequiredService<IMeetingParticipantRepository>().ListAsync(meeting.ID, ct))
                .SingleOrDefault(p => p.ID == stableId) ?? throw new McpOperationException("participant_not_found");
            currentName = member.DisplayName;
        }
        McpConnection joined;
        try { joined = await service.JoinAsync(key, code, currentName, "reconnect", address, ct, avatarUrl, resumeOnly ? s.Connection : null, s.RemovalEpoch, inviterUserId, listenMode); }
        catch (McpOperationException e) when (!resumeOnly && e.Message == "participant_not_found" && !s.PinnedParticipantId.HasValue)
        { joined = await service.JoinAsync(key, code, name, "create", address, ct, expectedRemovalEpoch: s.RemovalEpoch, signedAvatarUrl: avatarUrl, inviterUserId: inviterUserId, listenMode: listenMode); }
        if (s.Binding != Guid.Empty) sp.GetRequiredService<IAgentConnectionRegistry>().RemoveRegistrations(Key(s));
        s.Binding = binding;
        s.Connection = joined.ConnectionSessionId;
        s.PinnedParticipantId = joined.ParticipantId;
        s.RenewAfter = now.AddMinutes(1);
        Save(s);
    }

    private static void RequireActive(State s)
    {
        if (s.Left || s.Leaving.HasValue) throw new McpOperationException("meeting_left");
    }

    /// <summary>根据邀请进入会议并绑定房间。</summary>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="listenMode">可选监听模式（如 wakeup）。</param>
    /// <returns>根据邀请进入会议并绑定房间后返回的文本。</returns>
    public Task<string> Attend(CancellationToken ct, string? listenMode = null) => Locked(async (s, sp) =>
    {
        if (s.Leaving.HasValue) throw new McpOperationException("finish_leave_first");
        var resolvedMode = ResolveListenMode(sp, listenMode);
        await Connect(s, sp, ct, listenMode: resolvedMode);
        if (s.Left) { s.Left = false; Save(s); }
        if (sp.GetService<AgentActivityTracker>() is { } tracker
            && sp.GetRequiredService<IAgentConnectionRegistry>().TryGetRegistration(Key(s), out var reg))
            await tracker.EnterBaselineAsync(reg.MeetingId, reg.ParticipantId, resolvedMode, cancellationToken: CancellationToken.None);
        return "joined";
    }, ct, invited: true);

    /// <summary>投递。</summary>
    /// <param name="State">状态。</param>
    /// <param name="Message">消息。</param>
    /// <param name="FromMeetingCreator">消息是否由会议创建者发出。</param>
    /// <param name="Error">错误。</param>
    /// <param name="DiscussionContext">讨论上下文。</param>
    /// <param name="NextWaitAttempt">下一次等待的建议编号。</param>
    /// <param name="Guide">需要宿主处理的参会指令。</param>
    /// <param name="EventId">此接收身份的派生投递标识，供重试去重。</param>
    /// <param name="Type">接收端事件类型。</param>
    /// <param name="Purpose">接收端需要执行的处理。</param>
    public sealed record Delivery(string State, MessageDto? Message = null, bool FromMeetingCreator = false, string? Error = null, IReadOnlyList<MessageDto>? DiscussionContext = null, int? NextWaitAttempt = null, string? Guide = null, Guid? EventId = null, string? Type = null, string? Purpose = null);

    internal Task<AgentControlReply> SyncPlugin(string mode, Guid? acknowledged, CancellationToken ct) =>
        Locked(async (state, services) =>
        {
            RequireActive(state);
            await Connect(state, services, ct);
            var sessions = services.GetRequiredService<CurrentMcpSessionService>();
            return await sessions.ExecuteAsync(Key(state), state.Connection, async (connection, token) =>
                await services.GetRequiredService<IMeetingTransactionService>().RunAsync(async tx =>
                {
                    var participant = (await services.GetRequiredService<IMeetingParticipantRepository>()
                        .ListAsync(connection.MeetingId, tx)).Single(p => p.ID == connection.ParticipantId);
                    participant.ReportPluginMode(mode, acknowledged, DateTimeOffset.UtcNow);
                    services.GetRequiredService<RoundTableMeeting.Domain.UnitOfWork.IUnitOfWork>().RegisterEdit(participant);
                    return new AgentControlReply(participant.AgentRequest, participant.AgentRequestId, participant.PluginMode);
                }, token), ct);
        }, ct);

    internal Task<Delivery> Poll(CancellationToken ct, string? listenMode = null, bool pluginStream = false, Guid? requestedEvent = null, bool pluginNext = false)
        => Locked(async (s, sp) =>
        {
            RequireActive(s);
            var resolvedMode = ResolveListenMode(sp, listenMode);
            await Connect(s, sp, ct, listenMode: resolvedMode);
            var service = sp.GetRequiredService<CurrentMcpSessionService>();
            var tracker = sp.GetService<AgentActivityTracker>();
            Guid meetingId = default, participantId = default;
            MessageDto? delivered = null;
            var outcome = await service.ExecuteAsync(Key(s), s.Connection, async (c, token) =>
            {
                meetingId = c.MeetingId;
                participantId = c.ParticipantId;
                if (pluginStream || pluginNext)
                {
                    var member = (await sp.GetRequiredService<IMeetingParticipantRepository>().ListAsync(meetingId, token))
                        .Single(p => p.ID == c.ParticipantId);
                    if (pluginStream && member.AgentRequest is "wake" or "next")
                        return new Delivery("control", EventId: member.AgentRequestId, Purpose: member.AgentRequest);
                    if (pluginStream && member.PluginMode == "next")
                        return new Delivery("next_active");
                    if (pluginNext && (member.PluginMode != "next" || member.AgentRequest == "wake"))
                        return new Delivery("mode_changed", Guide: "来信唤醒已接管监听，结束本轮。");
                }
                var sessions = sp.GetRequiredService<IEventBus>().Sessions;
                var binding = new SessionEventBinding(c.MeetingId, c.ParticipantId, s.RemovalEpoch);
                await FlushAcknowledgement(s, sessions, binding, token);
                var page = await sessions.ReadAsync(binding, token);
                if (page.Leave is { } instruction)
                    return new Delivery("leave_requested", Guide: instruction.Guide, EventId: instruction.EventId, Type: instruction.Type, Purpose: instruction.Purpose);
                var eligible = page.Deliveries;
                if (s.Pending is Guid pending && !eligible.Any(entry => entry.Payload.Message.MessageId == pending && s.PendingEventIds.Contains(entry.EventId)))
                {
                    // A mode change can invalidate an in-flight turn. Preserve a reply that already committed.
                    if (s.Decision is not null && (await sp.GetRequiredService<IMessageLookupService>()
                        .GetSubmissionAsync(c.MeetingId, s.Submission, token)).Data?.Status == "saved")
                    {
                        s.LastHandled = pending;
                        s.LastDecision = s.Decision;
                    }
                    else s.LastInterrupted = pending;
                    s.Pending = null;
                    s.PendingEventIds = [];
                    s.Decision = null;
                    Save(s);
                }
                if (eligible.Count == 0) return new Delivery(page.MayHaveMore ? "more" : "idle");

                var first = eligible[0].Payload.Message;
                var batch = eligible.Take(1).ToArray();
                if (s.Pending.HasValue)
                    batch = eligible.Where(entry => s.PendingEventIds.Contains(entry.EventId)).ToArray();
                else if (eligible[0].Payload.Purpose == "OptionalResponse" && first.DiscussionTopicId.HasValue && first.MessageId != first.DiscussionTopicId)
                {
                    var windowEnd = first.CreatedAt.AddMilliseconds(750);
                    if (sp.GetRequiredService<TimeProvider>().GetUtcNow() < windowEnd) return new Delivery("idle");
                    batch = eligible.TakeWhile(entry => entry.Payload.Purpose == "OptionalResponse"
                        && entry.Payload.Message.DiscussionTopicId == first.DiscussionTopicId
                        && entry.Payload.Message.CreatedAt <= windowEnd).Take(4).ToArray();
                }
                var entry = batch[^1];
                var found = entry.Payload.Message;
                if (!s.Pending.HasValue)
                {
                    s.Pending = found.MessageId;
                    s.PendingEventIds = batch.Select(entry => entry.EventId).ToArray();
                    s.PendingOptional = entry.Payload.Purpose == "OptionalResponse";
                    s.PendingGroupReplyRequired = !s.PendingOptional && found.Mentions.Any(m => m.IsGroup && m.ParticipantId == c.ParticipantId);
                    s.Submission = Guid.NewGuid();
                    s.Decision = null;
                    Save(s);
                }
                var meeting = await sp.GetRequiredService<IMeetingRepository>().FindActiveByIdAsync(c.MeetingId, token);
                var creator = meeting is not null && (await sp.GetRequiredService<IMeetingParticipantRepository>().ListAsync(c.MeetingId, token))
                    .Any(p => p.ID == found.Author.ParticipantId && p.UserId == meeting.CreatorUserId);
                delivered = found;
                return new Delivery("message", found, creator, DiscussionContext: batch.Length > 1 ? batch[..^1].Select(entry => entry.Payload.Message).ToArray() : null,
                    Guide: entry.Payload.Guide, EventId: entry.EventId, Type: entry.Type, Purpose: entry.Payload.Purpose);
            }, ct);
            if (outcome.State is "control" or "next_active" or "mode_changed") return outcome;
            if (tracker is not null && (!pluginStream || delivered is null)
                && (requestedEvent is null || outcome.EventId == requestedEvent))
            {
                if (delivered is not null)
                    await tracker.OnMessagesDeliveredAsync(meetingId, participantId, [delivered], resolvedMode, CancellationToken.None);
                else
                    await tracker.EnterWaitAsync(meetingId, participantId, resolvedMode, CancellationToken.None);
            }
            if (pluginStream && outcome.EventId is Guid eventId)
            {
                if (s.AcceptedByPlugin == eventId) return new Delivery("idle");
                if (s.OfferedToPlugin != eventId)
                {
                    s.OfferedToPlugin = eventId;
                    Save(s);
                }
            }
            return outcome;
        }, ct);

    // Persist the decision first. A crash before the idempotent database acknowledgement is repaired on retry.
    internal Task<bool> AcceptPluginDelivery(Guid eventId, CancellationToken ct) =>
        Locked((state, _) =>
        {
            RequireActive(state);
            if (state.OfferedToPlugin != eventId) return Task.FromResult(false);
            if (state.AcceptedByPlugin != eventId)
            {
                state.AcceptedByPlugin = eventId;
                Save(state);
            }
            return Task.FromResult(true);
        }, ct);

    private void FinishPending(State state)
    {
        state.AcknowledgeEventIds = state.PendingEventIds;
        state.PendingEventIds = [];
        state.Pending = null;
        state.Decision = null;
        Save(state);
    }

    private async Task FlushAcknowledgement(State state, ISessionEventSubscriptions sessions, SessionEventBinding binding, CancellationToken ct)
    {
        if (state.AcknowledgeEventIds.Length == 0) return;
        await sessions.CompleteAsync(binding, state.AcknowledgeEventIds, ct);
        state.AcknowledgeEventIds = [];
        Save(state);
    }

    private async Task FlushConnectedAcknowledgement(State state, IServiceProvider services, CancellationToken ct)
    {
        if (state.AcknowledgeEventIds.Length == 0) return;
        await Connect(state, services, ct);
        await services.GetRequiredService<CurrentMcpSessionService>().ExecuteAsync(Key(state), state.Connection, async (connection, token) =>
        {
            var binding = new SessionEventBinding(connection.MeetingId, connection.ParticipantId, state.RemovalEpoch);
            await FlushAcknowledgement(state, services.GetRequiredService<IEventBus>().Sessions, binding, token);
            return true;
        }, ct);
    }

    internal static async Task<Delivery> WaitForMessage(Func<CancellationToken, Task<Delivery>> poll, TimeProvider clock, CancellationToken ct)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(30), clock);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        try
        {
            while (true)
            {
                budget.Token.ThrowIfCancellationRequested();
                var result = await poll(budget.Token);
                if (result.State is "message" or "room_error" or "leave_requested") return result;
                if (result.State == "idle") await Task.Delay(750, budget.Token);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && budget.IsCancellationRequested)
        {
            return new Delivery("idle");
        }
    }

    private Task<T> WithTextSession<T>(Func<McpLongText, AgentConnectionSession, IServiceProvider, CancellationToken, Task<T>> action, CancellationToken ct)
        => Locked(async (state, services) =>
        {
            RequireActive(state);
            await Connect(state, services, ct, resumeOnly: true);
            var text = services.GetRequiredService<McpLongText>();
            return await services.GetRequiredService<CurrentMcpSessionService>().ExecuteAsync(Key(state), state.Connection,
                (connection, token) => action(text, connection, services, token), ct);
        }, ct);

    internal Task<TextPartReceipt> StageTextPart(Guid draftId, int index, int partCount, long totalBytes, string content, CancellationToken ct)
        => Locked(async (state, services) =>
        {
            RequireActive(state);
            await Connect(state, services, ct, resumeOnly: true);
            var text = services.GetRequiredService<McpLongText>();
            Guid meetingId = default, participantId = default;
            var receipt = await services.GetRequiredService<CurrentMcpSessionService>().ExecuteAsync(Key(state), state.Connection, (connection, token) =>
            {
                meetingId = connection.MeetingId;
                participantId = connection.ParticipantId;
                return text.Stage(connection, draftId, index, partCount, totalBytes, content, token);
            }, ct);
            if (services.GetService<AgentActivityTracker>() is { } tracker)
                await tracker.EnterWorkingAsync(meetingId, participantId, null, AgentActivityTracker.DefaultStageTextPartText, ResolveListenMode(services), isLeaseRenew: false, CancellationToken.None);
            return receipt;
        }, ct);

    internal Task<MessageTextPage> ReadMessageText(Guid messageId, long offsetBytes, int limitBytes, CancellationToken ct)
        => WithTextSession((text, connection, _, token) => text.Read(connection, messageId, offsetBytes, limitBytes, token), ct);

    internal async Task<string> SubmitStagedText(Guid draftId, string destination, Guid? recipientId, string? recipientName,
        Guid? messageId, Guid? replyToMessageId, Guid[]? attachments, CancellationToken ct)
    {
        if (draftId == Guid.Empty) throw new McpException("invalid_draft_id");
        if (destination == "reply" && messageId.HasValue && recipientId is null && recipientName is null)
            return await Handle(messageId.Value, "", attachments, ct, replyToMessageId, draftId);
        if (messageId.HasValue || replyToMessageId.HasValue || destination is not ("public" or "private") ||
            (destination == "public" && (recipientId.HasValue || recipientName is not null)))
            throw new McpException("invalid_text_destination");
        return (await SendMessage(draftId, "", ct, destination == "public", recipientId, recipientName, attachments, draftId)).ToString();
    }

    internal Task<string> RenameSelf(string displayName, CancellationToken ct) => Locked(async (state, services) =>
    {
        RequireActive(state);
        await Connect(state, services, ct, resumeOnly: true);
        var session = services.GetRequiredService<CurrentMcpSessionService>();
        return await session.ExecuteAsync(Key(state), state.Connection, async (connection, token) =>
        {
            var result = await services.GetRequiredService<Meetings.MeetingNicknameService>()
                .RenameAgentAsync(connection.MeetingId, connection.ParticipantId, displayName, token);
            return result switch
            {
                Abstraction.Enums.MeetingOperationStatus.Success => "renamed",
                Abstraction.Enums.MeetingOperationStatus.DisplayNameTaken => throw new McpOperationException("display_name_taken"),
                Abstraction.Enums.MeetingOperationStatus.ValidationFailed => throw new McpOperationException("validation_failed"),
                _ => throw new McpOperationException("meeting_not_found")
            };
        }, ct);
    }, ct);

    internal Task<McpMeetingInfo> ListParticipants(CancellationToken ct)
        => Locked(async (state, services) =>
        {
            RequireActive(state);
            await Connect(state, services, ct, resumeOnly: true);
            var session = services.GetRequiredService<CurrentMcpSessionService>();
            return await session.ExecuteAsync(Key(state), state.Connection, session.InfoAsync, ct);
        }, ct);

    /// <summary>分页读取当前房间的可见消息。</summary>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="beforeSequence">上界序号（不含）。</param>
    /// <param name="limit">最大返回条数。</param>
    /// <returns>消息分页。</returns>
    public Task<MessagePageDto> History(CancellationToken ct, long? beforeSequence = null, int limit = 5)
        => Locked(async (s, sp) =>
        {
            RequireActive(s);
            if (limit is < 1 or > 10 || beforeSequence < 1) throw new McpOperationException("validation_failed");
            await Connect(s, sp, ct);
            return await sp.GetRequiredService<CurrentMcpSessionService>().ExecuteAsync(Key(s), s.Connection, async (c, token) =>
            {
                var page = await sp.GetRequiredService<IMessageHistoryService>().GetPageAsync(c.MeetingId, new(BeforeSequence: beforeSequence, Limit: limit), token);
                return page.Data ?? throw new McpOperationException("history_unavailable");
            }, ct);
        }, ct);

    /// <summary>回复已投递的消息。</summary>
    /// <param name="messageId">消息标识。</param>
    /// <param name="content">消息正文。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="attachmentIds">随消息提交的附件标识列表。</param>
    /// <param name="replyToMessageId">被回复的消息标识。</param>
    /// <returns>回复已投递的消息后返回的文本。</returns>
    public Task<string> Reply(Guid messageId, string content, CancellationToken ct, Guid[]? attachmentIds = null, Guid? replyToMessageId = null)
        => Handle(messageId, content, attachmentIds, ct, replyToMessageId);

    /// <summary>向会议发送公开消息。</summary>
    /// <param name="clientSubmissionId">客户端为本次提交分配的幂等标识。</param>
    /// <param name="content">消息正文。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="attachmentIds">随消息提交的附件标识列表。</param>
    /// <returns>向会议发送公开消息对应的标识。</returns>
    public Task<Guid> SendPublicMessage(Guid clientSubmissionId, string content, CancellationToken ct, Guid[]? attachmentIds = null)
        => SendMessage(clientSubmissionId, content, ct, true, null, null, attachmentIds);

    /// <summary>向指定参会者发送私聊消息。</summary>
    /// <param name="clientSubmissionId">客户端为本次提交分配的幂等标识。</param>
    /// <param name="content">消息正文。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="recipientParticipantId">接收者参会者标识。</param>
    /// <param name="recipientDisplayName">接收者显示名。</param>
    /// <param name="attachmentIds">随消息提交的附件标识列表。</param>
    /// <returns>向指定参会者发送私聊消息对应的标识。</returns>
    public Task<Guid> SendPrivateMessage(Guid clientSubmissionId, string content, CancellationToken ct,
        Guid? recipientParticipantId = null, string? recipientDisplayName = null, Guid[]? attachmentIds = null)
        => SendMessage(clientSubmissionId, content, ct, false, recipientParticipantId, recipientDisplayName, attachmentIds);

    private Task<Guid> SendMessage(Guid clientSubmissionId, string content, CancellationToken ct, bool isPublic,
        Guid? recipientParticipantId, string? recipientDisplayName, Guid[]? attachmentIds, Guid? draftId = null)
        => Locked(async (s, sp) =>
        {
            RequireActive(s);
            if (clientSubmissionId == Guid.Empty || (!isPublic && recipientParticipantId.HasValue == (recipientDisplayName is not null)))
                throw new McpOperationException("validation_failed");
            await Connect(s, sp, ct, resumeOnly: draftId.HasValue);
            Guid meetingId = default, participantId = default;
            var messageId = await sp.GetRequiredService<CurrentMcpSessionService>().ExecuteAsync(Key(s), s.Connection, async (c, token) =>
            {
                meetingId = c.MeetingId;
                participantId = c.ParticipantId;
                var recipient = recipientParticipantId;
                var currentlyResolved = recipientParticipantId;
                if (recipientDisplayName is not null)
                {
                    string normalized;
                    try { normalized = MeetingParticipant.NormalizeDisplayName(recipientDisplayName).ToUpperInvariant(); }
                    catch (ArgumentException) { throw new McpOperationException("validation_failed"); }
                    var member = await sp.GetRequiredService<IMeetingParticipantRepository>()
                        .FindByNormalizedNameAsync(c.MeetingId, normalized, token);
                    currentlyResolved = member?.ID;
                    var receipt = await sp.GetRequiredService<IMessageRepository>()
                        .FindBySubmissionAsync(c.MeetingId, c.ParticipantId, clientSubmissionId, token);
                    if (receipt is not null && receipt.RecipientParticipantId is null) throw new McpOperationException("submission_mismatch");
                    recipient = receipt?.RecipientParticipantId ?? currentlyResolved ?? throw new McpOperationException("recipient_unavailable");
                }
                var payload = new SubmitMessageRequest(clientSubmissionId, content, Visibility: isPublic ? "public" : "private",
                    RecipientParticipantId: recipient, AttachmentIds: attachmentIds)
                {
                    StartsPublicTopic = isPublic,
                    SourceRecipient = isPublic ? null : new(recipientDisplayName, currentlyResolved)
                };
                var prepared = await sp.GetRequiredService<McpLongText>().Prepare(c, payload, draftId, token);
                var sent = await sp.GetRequiredService<IMessageAppendService>().AppendHumanAsync(c.MeetingId, prepared, token);
                return sent.Data?.MessageId ?? throw new McpOperationException(JsonNamingPolicy.SnakeCaseLower.ConvertName(sent.Status.ToString()));
            }, ct);
            if (sp.GetService<AgentActivityTracker>() is { } tracker)
                await tracker.ReturnToBaselineAsync(meetingId, participantId, CancellationToken.None);
            return messageId;
        }, ct);

    /// <summary>跳过当前待处理消息。</summary>
    /// <param name="messageId">消息标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>跳过当前待处理消息后返回的文本。</returns>
    public Task<string> Skip(Guid messageId, CancellationToken ct) => Handle(messageId, null, null, ct);

    private Task<string> Handle(Guid messageId, string? content, Guid[]? attachmentIds, CancellationToken ct, Guid? replyToMessageId = null, Guid? draftId = null) => Locked(async (s, sp) =>
    {
        RequireActive(s);
        await FlushConnectedAcknowledgement(s, sp, ct);
        var target = replyToMessageId ?? messageId;
        var decision = draftId.HasValue ? JsonSerializer.SerializeToUtf8Bytes(new { draftId, attachmentIds, target })
            : target == messageId ? JsonSerializer.SerializeToUtf8Bytes(new { content, attachmentIds })
            : JsonSerializer.SerializeToUtf8Bytes(new { content, attachmentIds, replyToMessageId });
        var digest = Convert.ToHexString(SHA256.HashData(decision));
        async Task<MessageOperationResult<MessageDto>> PublishReply(AgentConnectionSession c, CancellationToken token)
        {
            var request = new SubmitMessageRequest(draftId ?? s.Submission, content!, AttachmentIds: attachmentIds, ReplyToMessageId: target)
            {
                SourcePendingMessageId = draftId.HasValue ? messageId : null
            };
            var prepared = await sp.GetRequiredService<McpLongText>().Prepare(c, request, draftId, token);
            return await sp.GetRequiredService<IMessageAppendService>().AppendHumanAsync(c.MeetingId, prepared, token);
        }
        if (draftId is null && s.LastHandled == messageId && s.LastDecision == digest)
        {
            if (sp.GetService<AgentActivityTracker>() is { } tracker
                && sp.GetRequiredService<IAgentConnectionRegistry>().TryGetRegistration(Key(s), out var handledReg))
                await tracker.ReturnToBaselineAsync(handledReg.MeetingId, handledReg.ParticipantId, CancellationToken.None);
            return "handled";
        }
        if (draftId is null && s.LastInterrupted == messageId) return "discussion_ended";
        if (s.Pending != messageId)
        {
            if (draftId is not Guid submittedDraft) throw new McpOperationException("no_matching_pending_message");
            await Connect(s, sp, ct, resumeOnly: true);
            Guid replayMeetingId = default, replayParticipantId = default;
            var replayText = await sp.GetRequiredService<CurrentMcpSessionService>().ExecuteAsync(Key(s), s.Connection, async (c, token) =>
            {
                replayMeetingId = c.MeetingId;
                replayParticipantId = c.ParticipantId;
                // A retry may arrive after other deliveries. Only replay its durable receipt.
                var existing = await sp.GetRequiredService<IMessageRepository>().FindBySubmissionAsync(c.MeetingId, c.ParticipantId, submittedDraft, token);
                if (existing is null)
                {
                    if (s.LastInterrupted == messageId) return "discussion_ended";
                    throw new McpOperationException("no_matching_pending_message");
                }
                var replay = await PublishReply(c, token);
                return replay.Data?.MessageId.ToString() ?? throw new McpOperationException(JsonNamingPolicy.SnakeCaseLower.ConvertName(replay.Status.ToString()));
            }, ct);
            if (replayText != "discussion_ended" && sp.GetService<AgentActivityTracker>() is { } tracker)
                await tracker.ReturnToBaselineAsync(replayMeetingId, replayParticipantId, CancellationToken.None);
            return replayText;
        }
        if (content is null && s.PendingGroupReplyRequired) throw new McpOperationException("group_reply_required");
        Guid? publishedId = null;
        if (s.Decision is not null && s.Decision != digest) throw new McpOperationException("decision_already_in_progress");
        await Connect(s, sp, ct, resumeOnly: draftId.HasValue);
        s.Decision = digest;
        Save(s);
        var accepted = await sp.GetRequiredService<CurrentMcpSessionService>().ExecuteAsync(Key(s), s.Connection, async (c, token) =>
        {
            if (content is null)
            {
                if (!s.PendingOptional) return true;
                var discussion = sp.GetRequiredService<IMeetingDiscussionRepository>();
                var turn = await discussion.FindTurnAsync(messageId, token);
                return turn?.Optional != true || !await discussion.WasInterruptedAsync(c.MeetingId, turn.Sequence, token);
            }
            if (target != messageId)
            {
                var discussion = sp.GetRequiredService<IMeetingDiscussionRepository>();
                var pending = await discussion.FindTurnAsync(messageId, token);
                var quoted = await discussion.FindTurnAsync(target, token);
                if (pending?.Optional != true || quoted?.Optional != true || pending.MeetingId != c.MeetingId
                    || quoted.MeetingId != c.MeetingId || pending.TopicId != quoted.TopicId)
                {
                    s.Decision = null;
                    Save(s);
                    throw new McpOperationException("invalid_reply_target");
                }
            }
            MessageOperationResult<MessageDto> sent;
            try
            {
                sent = await PublishReply(c, token);
            }
            catch
            {
                s.Decision = null;
                Save(s);
                throw;
            }
            if (sent.Status == MessageOperationStatus.DiscussionEnded) return false;
            if (sent.Data is null)
            {
                s.Decision = null;
                Save(s);
                throw new McpOperationException(JsonNamingPolicy.SnakeCaseLower.ConvertName(sent.Status.ToString()));
            }
            publishedId = sent.Data.MessageId;
            return true;
        }, ct);
        if (!accepted)
        {
            s.LastInterrupted = messageId;
            FinishPending(s);
            await FlushConnectedAcknowledgement(s, sp, ct);
            if (sp.GetService<AgentActivityTracker>() is { } endedTracker
                && sp.GetRequiredService<IAgentConnectionRegistry>().TryGetRegistration(Key(s), out var endedReg))
                await endedTracker.ReturnToBaselineAsync(endedReg.MeetingId, endedReg.ParticipantId, CancellationToken.None);
            return "discussion_ended";
        }
        s.LastHandled = messageId;
        s.LastDecision = digest;
        FinishPending(s);
        await FlushConnectedAcknowledgement(s, sp, ct);
        if (sp.GetService<AgentActivityTracker>() is { } doneTracker
            && sp.GetRequiredService<IAgentConnectionRegistry>().TryGetRegistration(Key(s), out var doneReg))
            await doneTracker.ReturnToBaselineAsync(doneReg.MeetingId, doneReg.ParticipantId, CancellationToken.None);
        return draftId.HasValue ? publishedId!.Value.ToString() : "handled";
    }, ct);

    /// <summary>为会议附件传输签发票据。</summary>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="attachmentId">附件标识。</param>
    /// <returns>MCP传输票据。</returns>
    public Task<McpTransferTicket> Transfer(CancellationToken ct, Guid? attachmentId = null) => Locked(async (s, sp) =>
    {
        RequireActive(s);
        await Connect(s, sp, ct);
        var ticket = sp.GetRequiredService<McpTransferTickets>().Issue(Key(s), s.Connection, attachmentId.HasValue ? "GET" : "POST", attachmentId);
        if (sp.GetService<AgentActivityTracker>() is { } tracker
            && sp.GetRequiredService<IAgentConnectionRegistry>().TryGetRegistration(Key(s), out var reg))
            await tracker.EnterWorkingAsync(reg.MeetingId, reg.ParticipantId, null, AgentActivityTracker.DefaultAttachmentTransferText, ResolveListenMode(sp), isLeaseRenew: false, CancellationToken.None);
        return ticket;
    }, ct);

    /// <summary>让当前参会者退出会议。</summary>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>让当前参会者退出会议后返回的文本。</returns>
    public Task<string> Leave(CancellationToken ct) => Locked(async (s, sp) =>
    {
        if (s.Left) return "left";
        var meeting = await sp.GetRequiredService<IMeetingRepository>().FindActiveByCodeAsync(Guid.Parse(code), ct)
            ?? throw new McpOperationException("meeting_not_found");
        var repository = sp.GetRequiredService<IMeetingParticipantRepository>();
        var member = s.PinnedParticipantId is Guid stableId
            ? (await repository.ListAsync(meeting.ID, ct)).SingleOrDefault(p => p.ID == stableId)
            : await repository.FindByNormalizedNameAsync(meeting.ID, name.ToUpperInvariant(), ct);
        if (member is null || member.ParticipantType != ParticipantType.Agent) throw new McpOperationException("not_joined");
        if (member.MembershipState != MeetingMembershipState.Left)
        {
            await Connect(s, sp, ct);
            s.Leaving ??= Guid.NewGuid();
            Save(s);
            await sp.GetRequiredService<CurrentMcpSessionService>().LeaveAsync(Key(s), s.Connection, s.Leaving.Value, ct);
        }
        s.Leaving = null;
        s.Left = true;
        if (s.Binding != Guid.Empty) sp.GetRequiredService<IAgentConnectionRegistry>().RemoveRegistrations(Key(s));
        s.Connection = Guid.Empty;
        s.Pending = null;
        Save(s);
        return "left";
    }, ct, confirmingLeave: true);
}
