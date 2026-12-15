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
        public Guid? OfferedToPlugin { get; set; }
        public Guid? AcceptedByPlugin { get; set; }
        public Guid? PluginClaim { get; set; }
        public int? NativeAttempt { get; set; }
        public Guid? NativeClaim { get; set; }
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
            if (invited && roomParticipantId is Guid seat)
            {
                state.PinnedParticipantId = seat;
                var room = await scope.ServiceProvider.GetRequiredService<IMeetingRepository>().FindActiveByCodeAsync(Guid.Parse(code), ct);
                var target = room == null ? null : (await scope.ServiceProvider.GetRequiredService<IMeetingParticipantRepository>().ListAsync(room.ID, ct)).SingleOrDefault(m => m.ID == seat);
                if (target == null || target.RemovalEpoch != roomEpoch || target.MembershipState != Domain.Enums.MeetingMembershipState.Joined)
                    throw new McpOperationException("membership_left");
            }
            if (state.Owner is not null && state.Owner != owner)
            {
                if (!invited) throw new McpOperationException("invitation_changed");
                // A fresh invitation must pass the ordinary offline-only reconnect check.
                state.Connection = Guid.Empty;
                state.PluginClaim = state.NativeClaim = null;
                state.NativeAttempt = null;
            }
            var services = scope.ServiceProvider;
            var meeting = await services.GetRequiredService<IMeetingRepository>().FindActiveByCodeAsync(Guid.Parse(code), ct);
            if (meeting is not null)
            {
                var members = services.GetRequiredService<IMeetingParticipantRepository>();
                var participant = state.PinnedParticipantId is Guid pinned
                    ? (await members.ListAsync(meeting.ID, ct)).SingleOrDefault(p => p.ID == pinned)
                    : await members.FindByNormalizedNameAsync(meeting.ID, name.ToUpperInvariant(), ct);
                if (participant is not null && participant.InviterUserId != inviterUserId
                    && !(participant.InviterUserId is null && inviterUserId == meeting.CreatorUserId))
                {
                    if (!invited) throw new McpOperationException("inviter_mismatch");
                    state.Connection = Guid.Empty;
                }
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
        finally { gate.Release(); }
    }

    private static McpTransportSessionKey Key(State state) => McpTransportSessionKey.FromDigest(state.Binding.ToByteArray());

    private static string? ResolveListenMode(IServiceProvider sp, string? explicitMode = null)
        => explicitMode ?? sp.GetService<IHttpContextAccessor>()?.HttpContext?.Request.Headers[AgentActivityTracker.ListenModeHeaderName].FirstOrDefault();

    private async Task Connect(State s, IServiceProvider sp, CancellationToken ct, bool resumeOnly = false, string? listenMode = null, bool signedAdmission = false)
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
        try { joined = await service.JoinAsync(key, code, currentName, "reconnect", address, ct, avatarUrl, resumeOnly ? s.Connection : null, s.RemovalEpoch, inviterUserId, listenMode, expectedSeat: roomParticipantId, signedAdmission: signedAdmission); }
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
        await Connect(s, sp, ct, listenMode: resolvedMode, signedAdmission: true);
        if (s.Left) { s.Left = false; Save(s); }
        if (sp.GetService<AgentActivityTracker>() is { } tracker
            && sp.GetRequiredService<IAgentConnectionRegistry>().TryGetRegistration(Key(s), out var reg))
            await tracker.EnterBaselineAsync(reg.MeetingId, reg.ParticipantId, resolvedMode, cancellationToken: CancellationToken.None);
        return "joined";
    }, ct, invited: true);

    /// <summary>投递。</summary>
    /// <param name="State">状态。</param>
    /// <param name="Error">错误。</param>
    /// <param name="NextWaitAttempt">下一次等待的建议编号。</param>
    /// <param name="Guide">需要宿主处理的参会指令。</param>
    /// <param name="EventId">此接收身份的派生投递标识，供重试去重。</param>
    /// <param name="Type">接收端事件类型。</param>
    /// <param name="Purpose">接收端需要执行的处理。</param>
    public sealed record Delivery(string State, string? Error = null, int? NextWaitAttempt = null, string? Guide = null, Guid? EventId = null, string? Type = null, string? Purpose = null)
    {
        /// <summary>默认会议行动由实际回复或跳过完成。</summary>
        public bool BusinessAction { get; init; }

        /// <summary>事件发生时的结构化场景数据。</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public JsonElement? SceneData { get; init; }
    }

    internal Task<AgentControlReply> SyncPlugin(string mode, Guid? acknowledged, CancellationToken ct) =>
        Locked(async (state, services) =>
        {
            RequireActive(state);
            await Connect(state, services, ct);
            var sessions = services.GetRequiredService<CurrentMcpSessionService>();
            return await sessions.ExecuteAsync(Key(state), state.Connection, async (connection, token) =>
            {
                var changed = false;
                var seen = services.GetRequiredService<TimeProvider>().GetUtcNow();
                var reply = await services.GetRequiredService<IMeetingTransactionService>().RunAsync(async tx =>
                {
                    var members = services.GetRequiredService<IMeetingParticipantRepository>();
                    var participant = await members.GetMemberAsync(connection.MeetingId, connection.ParticipantId, tx);
                    var previous = (participant.PluginMode, participant.AgentRequestId);
                    var wasOffline = participant.PluginSeenAt is null || participant.PluginSeenAt + MeetingParticipant.PluginHeartbeatLifetime <= seen;
                    participant.ReportPluginMode(mode, acknowledged, seen);
                    var controlChanged = previous != (participant.PluginMode, participant.AgentRequestId);
                    changed = wasOffline || controlChanged;
                    if (controlChanged)
                        services.GetRequiredService<RoundTableMeeting.Domain.UnitOfWork.IUnitOfWork>().RegisterEdit(participant);
                    else
                        await members.SaveHeartbeatAsync(participant, tx);
                    return new AgentControlReply(participant.AgentRequest, participant.AgentRequestId, participant.PluginMode);
                }, token);
                services.GetRequiredService<Scenes.HarnessPresence>().Observe(connection.MeetingId, connection.ParticipantId, seen);
                if (changed) await services.GetRequiredService<Scenes.SceneRosterNotifications>().PublishAsync(connection.MeetingId);
                return reply;
            }, ct);
        }, ct);

    internal Task<bool> CompleteDelivery(Guid eventId, CancellationToken ct)
        => Locked(async (state, services) =>
        {
            RequireActive(state);
            await Connect(state, services, ct);
            return await services.GetRequiredService<CurrentMcpSessionService>().ExecuteAsync(Key(state), state.Connection,
                async (connection, token) =>
                {
                    return await services.GetRequiredService<Scenes.SceneActivities>().Transition(connection.MeetingId,
                        connection.ParticipantId,state.RemovalEpoch,eventId,token);
                }, ct);
        }, ct);

    internal Task<object> Scene(Guid generation, string? tool, JsonElement input, CancellationToken ct, bool roomChat = false)
        => Locked(async (state, services) =>
        {
            RequireActive(state);
            await Connect(state, services, ct);
            var runtime = services.GetRequiredService<Scenes.SceneRuntime>();
            return await services.GetRequiredService<CurrentMcpSessionService>().ExecuteAsync(Key(state), state.Connection,
                async (connection, token) =>
                {
                    if (roomChat)
                    {
                        generation = await runtime.ChatGeneration(connection.MeetingId,connection.ParticipantId,true,token);
                        if (tool == null) return new { tools = runtime.RoomTools };
                        if (!runtime.RoomTools.Any(t => t.Name == tool)) throw new ArgumentException("未知房间聊天工具。");
                    }
                    if (tool == null) return await runtime.AgentTools(connection.MeetingId,connection.ParticipantId,token);
                    var result = await runtime.Invoke(connection.MeetingId,connection.ParticipantId,true,null,generation,tool,input,token,owner);
                    return result is RoundTableMeeting.Scene.Sdk.SceneTransferIntent intent
                        ? Scenes.SceneTransferTickets.Issue(services,state.Binding,state.Connection,connection.MeetingId,connection.ParticipantId,generation,intent)
                        : result;
                }, ct);
        }, ct);

    internal Task<Delivery> Poll(CancellationToken ct, string? listenMode = null, bool pluginStream = false, Guid? requestedEvent = null, bool pluginNext = false, bool preview = false, bool reconnect = false, int? waitAttempt = null)
        => Locked(async (s, sp) =>
        {
            RequireActive(s);
            var resolvedMode = ResolveListenMode(sp, listenMode);
            await Connect(s, sp, ct, listenMode: resolvedMode);
            var service = sp.GetRequiredService<CurrentMcpSessionService>();
            var tracker = sp.GetService<AgentActivityTracker>();
            Guid meetingId = default, participantId = default;
            var outcome = await service.ExecuteAsync(Key(s), s.Connection, async (c, token) =>
            {
                meetingId = c.MeetingId;
                participantId = c.ParticipantId;
                if (pluginStream || pluginNext)
                {
                    var member = await sp.GetRequiredService<IMeetingParticipantRepository>()
                        .GetMemberAsync(meetingId, c.ParticipantId, token);
                    if (pluginStream && member.AgentRequest is "wake" or "next")
                        return new Delivery("control", EventId: member.AgentRequestId, Purpose: member.AgentRequest);
                    if (pluginStream && member.PluginMode == "next")
                        return new Delivery("next_active");
                    if (pluginNext && (member.PluginMode != "next" || member.AgentRequest == "wake"))
                        return new Delivery("mode_changed", Guide: "来信唤醒已接管监听，结束本轮。");
                }
                var sessions = sp.GetRequiredService<IEventBus>().Sessions;
                var binding = new SessionEventBinding(c.MeetingId, c.ParticipantId, s.RemovalEpoch);
                var page = await sessions.ReadAsync(binding, token);
                if (page.Leave is { } instruction)
                    return new Delivery("leave_requested", Guide: instruction.Guide, EventId: instruction.EventId, Type: instruction.Type, Purpose: instruction.Purpose);
                var activities = sp.GetRequiredService<Scenes.SceneActivities>();
                if (!preview && waitAttempt.HasValue && s.NativeAttempt == waitAttempt && s.NativeClaim is Guid previous)
                {
                    var replay = await activities.Claim(binding, previous, token, allowClaimed: true);
                    if (replay != null) return replay;
                }
                var item = requestedEvent ?? page.Deliveries.FirstOrDefault()?.EventId;
                if (item is not Guid id) return new Delivery(page.MayHaveMore ? "more" : "idle");
                if (pluginStream || preview)
                {
                    var candidate = page.Deliveries.First();
                    return new Delivery("event", Guide: candidate.Payload.Guide, EventId: id,
                        Type: candidate.Type, Purpose: candidate.Payload.Purpose);
                }
                // A lost /read response can be retried. A historical takeover has no /read checkpoint.
                void BeforeClaim()
                {
                    if (requestedEvent.HasValue) s.PluginClaim = id;
                    else
                    {
                        s.NativeAttempt = waitAttempt;
                        s.NativeClaim = id;
                    }
                    Save(s);
                }
                return await activities.Claim(binding, id, token, requestedEvent.HasValue && s.PluginClaim == id,
                    requestedEvent.HasValue || waitAttempt.HasValue ? BeforeClaim : null) ?? new Delivery(requestedEvent.HasValue ? "stale" : "more");
            }, ct);
            if ((!preview || pluginNext) && outcome.State == "idle" && tracker is not null)
                await tracker.EnterWaitAsync(meetingId, participantId, resolvedMode, CancellationToken.None);
            if (pluginStream && outcome.EventId is Guid eventId)
            {
                if (!reconnect && s.AcceptedByPlugin == eventId) return new Delivery("idle");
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

    internal sealed class InboxWatch(CommittedNotifications notifications, Guid? member) : IDisposable
    {
        internal ChangeSignal Signal { get; } = new();
        internal void Start() => notifications.MemberChanged += Changed;
        private void Changed(Guid id) { if (!member.HasValue || member == id) Signal.Notify(); }
        /// <inheritdoc/>
        public void Dispose() => notifications.MemberChanged -= Changed;
    }

    internal InboxWatch WatchInbox()
    {
        using var scope = scopes.CreateScope();
        var watch = new InboxWatch(scope.ServiceProvider.GetRequiredService<CommittedNotifications>(), roomParticipantId);
        watch.Start();
        return watch;
    }

    internal Task<bool> RenewWait(CancellationToken ct) => Locked(async (state, services) =>
    {
        RequireActive(state);
        await Connect(state, services, ct, resumeOnly: true);
        return true;
    }, ct);

    internal async Task<Delivery> WaitForMessage(string? listenMode, TimeProvider clock, CancellationToken ct, bool preview = false, int? waitAttempt = null)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(30), clock);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        using var watch = WatchInbox();
        try
        {
            while (true)
            {
                var next = watch.Signal.Next;
                var result = await Poll(budget.Token, listenMode, preview: preview, waitAttempt: waitAttempt);
                if (result.State == "more") continue;
                if (result.State != "idle") return result;
                while (!next.IsCompleted)
                {
                    try { await next.WaitAsync(TimeSpan.FromMinutes(1), clock, budget.Token); }
                    catch (TimeoutException) { await RenewWait(budget.Token); }
                }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            return new Delivery("idle");
        }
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
        Save(s);
        return "left";
    }, ct, confirmingLeave: true);
}
