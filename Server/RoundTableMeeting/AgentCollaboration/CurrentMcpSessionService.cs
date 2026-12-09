using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Application.Avatars;
using RoundTableMeeting.Application.EventBus;
using RoundTableMeeting.Abstraction.Contracts.Meetings;
using RoundTableMeeting.Domain.AgentCollaboration;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Application.AgentCollaboration;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Domain.UnitOfWork;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>Current MCP adapter. Historical task/delivery cursors are never used as message positions. 管理 MCP 参会连接的加入、续租、接管与断开。</summary>
/// <param name="meetings">会议仓储。</param>
/// <param name="participants">会议中的参会身份及成员状态仓储。</param>
/// <param name="agents">Agent协作仓储。</param>
/// <param name="unitOfWork">登记实体变更并提交的工作单元。</param>
/// <param name="transactions">事务执行器。</param>
/// <param name="registry">Agent连接登记表。</param>
/// <param name="joins">Agent加入协调器。</param>
/// <param name="gate">会议实时并发访问控制。</param>
/// <param name="actor">执行操作的身份。</param>
/// <param name="lifecycle">会议生命周期服务。</param>
/// <param name="notifier">Agent活动状态向订阅者发送状态变化的通知服务。</param>
/// <param name="activity">Agent活动状态服务。</param>
/// <param name="time">提供当前时间的时钟。</param>
/// <param name="rateLimiter">Agent加入频率限制器。</param>
/// <param name="recovery">Agent恢复仓储。</param>
/// <param name="membershipLifecycle">会议生命周期仓储。</param>
/// <param name="termination">会议实时终止服务。</param>
/// <param name="presence">在线状态。</param>
/// <param name="accounts">账号集合。</param>
/// <param name="eventBus">从准入事实派生网页名单更新的总线。</param>
/// <param name="avatars">头像仓储。</param>
/// <param name="tracker">纯内存 Agent 活动状态跟踪器。</param>
public sealed class CurrentMcpSessionService(IMeetingRepository meetings, IMeetingParticipantRepository participants,
    IAgentCollaborationRepository agents, IUnitOfWork unitOfWork, AgentActivityTransactions transactions,
    IAgentConnectionRegistry registry, IAgentJoinCoordinator joins, IMeetingRealtimeGate gate,
    MeetingAgentContext actor, IMeetingLifecycleService lifecycle, IAgentActivityNotifier notifier,
    IAgentActivityService activity, TimeProvider time, IAgentJoinRateLimiter rateLimiter,
    IAgentRecoveryRepository recovery, IMeetingLifecycleRepository membershipLifecycle, IMeetingRealtimeTermination termination, RoundTableMeeting.RealtimeChat.MeetingPresenceRegistry presence,
    RoundTableMeeting.RealtimeChat.HumanAccountPresence accounts,
    IEventBus eventBus, IAvatarRepository avatars, AgentActivityTracker? tracker = null)
{
    /// <summary>租约秒数。</summary>
    public const int LeaseSeconds = 300;
    private bool notifyAfterOperation;
    // Called while the subscription holds the meeting gate; never revive historical task connections.
    /// <summary>获取会议中当前在线的参会者。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>标识列表。</returns>
    public async Task<IReadOnlyList<Guid>> GetOnlineAsync(Guid meetingId, CancellationToken ct)
    {
        var online = new List<Guid>();
        foreach (var r in registry.ListRegistrations(meetingId))
        {
            var c = await agents.FindConnectionAsync(meetingId, r.ConnectionSessionId, ct);
            var cursor = await agents.FindCursorAsync(meetingId, r.ParticipantId, ct);
            if (c?.Transport == AgentConnectionSession.ParticipantSequenceTransport && c.State == AgentConnectionState.Connected
                && c.LeaseExpiresAtUtc > time.GetUtcNow() && c.ConnectionGeneration == r.ConnectionGeneration
                && cursor?.CurrentConnectionId == c.ID && c.McpTransportBinding == r.TransportBinding)
                online.Add(r.ParticipantId);
        }
        return online;
    }
        /// <summary>将参会身份加入会议。</summary>
        /// <param name="transport">传输会话。</param>
        /// <param name="meetingCode">入会码。</param>
        /// <param name="displayName">显示名。</param>
        /// <param name="joinMode">加入模式。</param>
        /// <param name="address">地址。</param>
        /// <param name="ct">用于取消本次操作的令牌。</param>
        /// <param name="expectedConnection">调用方期望继续使用的连接标识。</param>
        /// <param name="signedAdmission">是否使用已核验的邀请发起入会。</param>
        /// <param name="expectedSeat">顶替邀请指定的原成员。</param>
        /// <param name="expectedRemovalEpoch">客户端记录的成员移除代次。</param>
        /// <param name="signedAvatarUrl">已验签的头像地址。</param>
        /// <param name="listenMode">可选监听模式（如 wakeup）。</param>
        /// <returns>MCP连接。</returns>
    /// <param name="inviterUserId">签发邀请的账号。</param>
        public async Task<McpConnection> JoinAsync(McpTransportSessionKey transport, string meetingCode, string displayName,
        string joinMode, string? address, CancellationToken ct, string signedAvatarUrl, Guid? expectedConnection = null, long? expectedRemovalEpoch = null, Guid? inviterUserId = null, string? listenMode = null, Guid? expectedSeat = null, bool signedAdmission = false)
    {
        if (!Guid.TryParse(meetingCode, out var code) || joinMode is not ("create" or "reconnect")) throw new McpOperationException("validation_failed");
        var name = MeetingParticipant.NormalizeDisplayName(displayName);
        if (!rateLimiter.TryAcquire(address, meetingCode, name, transport, out _)) throw new McpOperationException("rate_limited");
        await using var reservation = await registry.ReserveTransportAsync(transport, ct);
        var meeting = await meetings.FindActiveByCodeAsync(code, ct) ?? throw new McpOperationException("meeting_not_found");
        using var shared = await gate.AcquireSharedAsync(meeting.ID, ct);
        if (shared is null) throw new McpOperationException("meeting_deleting");
        await using var participantLock = await joins.AcquireAsync(meeting.ID, name.ToUpperInvariant(), ct);
        if (registry.TryGetRegistration(transport, out var already))
        {
            if (expectedConnection.HasValue && already.ConnectionSessionId != expectedConnection)
                throw new McpOperationException("connection_unavailable");
            if (!registry.IsRegistered(already.MeetingId, already.ParticipantId, already.ConnectionSessionId, already.TransportBinding)) throw new McpOperationException("new_transport_required");
            var existing = (await participants.ListAsync(meeting.ID, ct)).SingleOrDefault(p => p.ID == already.ParticipantId);
            if (already.MeetingId != meeting.ID || existing?.NormalizedDisplayName != name.ToUpperInvariant()) throw new McpOperationException("transport_already_bound");
            if (expectedSeat.HasValue && (existing.ID != expectedSeat || existing.RemovalEpoch != expectedRemovalEpoch)) throw new McpOperationException("membership_left");
            if (existing.InviterUserId != inviterUserId && !(existing.InviterUserId is null && inviterUserId == meeting.CreatorUserId)) throw new McpOperationException("inviter_mismatch");
            var connection = await ValidateAsync(transport, already.ConnectionSessionId, ct);
            if (tracker is not null)
                await tracker.EnterBaselineAsync(already.MeetingId, already.ParticipantId, listenMode, cancellationToken: CancellationToken.None);
            return await DescribeAsync(connection, existing, ct);
        }
        if (registry.ContainsTransport(transport)) throw new McpOperationException("new_transport_required");
        AgentConnectionRegistration? previous = null;
        var joined = await transactions.RunAsync(meeting.ID, async token =>
        {
            if (await meetings.FindActiveByIdAsync(meeting.ID, token) is null) throw new McpOperationException("meeting_not_found");
            var p = await participants.FindByNormalizedNameAsync(meeting.ID, name.ToUpperInvariant(), token);
            if (expectedSeat.HasValue && (p?.ID != expectedSeat || p.MembershipState != MeetingMembershipState.Joined)) throw new McpOperationException("membership_left");
            if (expectedRemovalEpoch.HasValue && (p?.RemovalEpoch ?? 0) != expectedRemovalEpoch) throw new McpOperationException("membership_left");
            if (p is not null && (p.ParticipantType != ParticipantType.Agent || (joinMode == "create" && !signedAdmission))) throw new McpOperationException("display_name_taken");
            if (p is null && joinMode != "create") throw new McpOperationException("participant_not_found");
            if (!signedAdmission && p is not null && p.InviterUserId != inviterUserId && !(p.InviterUserId is null && inviterUserId == meeting.CreatorUserId)) throw new McpOperationException("inviter_mismatch");
            var joiningMembership = p is null || p.MembershipState == MeetingMembershipState.Left;
            if (p is null) { p = MeetingParticipant.CreateAgent(meeting.ID, name, time.GetUtcNow(), inviterUserId); unitOfWork.RegisterAdd(p); }
            await avatars.SetAgentAsync(p.ID, signedAvatarUrl, token);
            await AvatarColors.ReserveAsync(avatars, p, signedAvatarUrl, token);
            var cursor = await agents.FindCursorAsync(meeting.ID, p.ID, token);
            if (expectedConnection.HasValue)
            {
                if (p.MembershipState != MeetingMembershipState.Joined) throw new McpOperationException("membership_left");
                if (cursor?.CurrentConnectionId != expectedConnection) throw new McpOperationException("connection_unavailable");
            }
            if (cursor is null) { cursor = AgentContextCursor.Create(meeting.ID, p.ID, time.GetUtcNow()); unitOfWork.RegisterAdd(cursor); }
            previous = registry.ListRegistrations(meeting.ID).SingleOrDefault(r => r.ParticipantId == p.ID);
            var old = cursor.CurrentConnectionId is Guid oldId ? await agents.FindConnectionAsync(meeting.ID, oldId, token) : null;
            if (previous is not null && old?.State == AgentConnectionState.Connected && old.LeaseExpiresAtUtc > time.GetUtcNow()) throw new McpOperationException("agent_online");
            var now = time.GetUtcNow();
            var next = AgentConnectionSession.CreateParticipantSequence(meeting.ID, p.ID, transport.ToStorageBinding(), cursor.NextConnectionGeneration(), now);
            if (old is not null && !await recovery.SupersedeAsync(new AgentConnectionFence(old.MeetingId, old.ParticipantId, old.ID,
                old.ConnectionGeneration, old.BindingVersion, old.McpTransportBinding), next.ID, now, token))
                throw new McpOperationException("connection_conflict");
            if (signedAdmission && inviterUserId is Guid inviter) p.AssignAgentInviter(inviter);
            p.Rejoin(); unitOfWork.RegisterEdit(p);
            if (joiningMembership) eventBus.Publish(new ParticipantJoined(p, await participants.ListAsync(meeting.ID, token)));
            next.Activate(1, now, LeaseSeconds); unitOfWork.RegisterAdd(next);
            cursor.AssignConnection(next, now); unitOfWork.RegisterEdit(cursor);
            return (Connection: next, Participant: p);
        }, ct);
        var registration = Registration(joined.Connection);
        if (!registry.TryActivate(transport, registration, previous)) throw new McpOperationException("new_transport_required");
        await participantLock.DisposeAsync(); shared.Dispose();
        var revision = await NotifyAsync(meeting.ID, joined.Participant.ID);
        if (tracker is not null)
            await tracker.EnterBaselineAsync(meeting.ID, joined.Participant.ID, listenMode, revision, CancellationToken.None);
        return await DescribeAsync(joined.Connection, joined.Participant, ct);
    }

    /// <summary>核对绑定并在当前参会身份下执行指定操作。</summary>
    /// <typeparam name="T">操作返回的数据类型。</typeparam>
    /// <param name="transport">传输会话。</param>
    /// <param name="connectionId">连接标识。</param>
    /// <param name="operation">需要执行的操作。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>业务回调的返回值。</returns>
    public async Task<T> ExecuteAsync<T>(McpTransportSessionKey transport, Guid connectionId,
        Func<AgentConnectionSession, CancellationToken, Task<T>> operation, CancellationToken ct)
    {
        if (!registry.TryGetRegistration(transport, out var r) || r.ConnectionSessionId != connectionId) throw new McpOperationException("connection_unavailable");
        using var shared = await gate.AcquireSharedAsync(r.MeetingId, ct);
        if (shared is null) throw new McpOperationException("meeting_deleting");
        var participant = (await participants.ListAsync(r.MeetingId, ct)).SingleOrDefault(p => p.ID == r.ParticipantId)
            ?? throw new McpOperationException("meeting_not_found");
        await using var participantLock = await joins.AcquireAsync(r.MeetingId, participant.NormalizedDisplayName, ct);
        var connection = await ValidateAsync(transport, connectionId, ct);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, registry.GetBindingCancellationToken(transport, r));
        var remaining = connection.LeaseExpiresAtUtc!.Value - time.GetUtcNow();
        if (remaining <= TimeSpan.Zero) throw new McpOperationException("connection_expired_reconnect");
        linked.CancelAfter(remaining);
        using var identity = actor.Enter(r.MeetingId, r.ParticipantId);
        var result = await operation(connection, linked.Token);
        identity.Dispose(); await participantLock.DisposeAsync(); shared.Dispose();
        if (notifyAfterOperation)
        {
            notifyAfterOperation = false;
            var revision = await NotifyAsync(r.MeetingId, r.ParticipantId);
            if (tracker is not null)
                await tracker.MarkOfflineAsync(r.MeetingId, r.ParticipantId, onlyIfNoWakeupChannel: false, minimumRevision: revision, CancellationToken.None);
        }
        return result;
    }

    /// <summary>验证输入和当前操作条件。</summary>
    /// <param name="transport">传输会话。</param>
    /// <param name="connectionId">连接标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>Agent 在会议中的连接会话。</returns>
    public async Task<AgentConnectionSession> ValidateAsync(McpTransportSessionKey transport, Guid connectionId, CancellationToken ct)
    {
        if (!registry.TryGetRegistration(transport, out var r) || r.ConnectionSessionId != connectionId) throw new McpOperationException("connection_unavailable");
        if (!registry.IsRegistered(r.MeetingId, r.ParticipantId, r.ConnectionSessionId, r.TransportBinding)) throw new McpOperationException("connection_unavailable");
        if (await meetings.FindActiveByIdAsync(r.MeetingId, ct) is null) throw new McpOperationException("meeting_not_found");
        var p = (await participants.ListAsync(r.MeetingId, ct)).SingleOrDefault(p => p.ID == r.ParticipantId);
        if (p?.MembershipState != MeetingMembershipState.Joined) throw new McpOperationException("membership_left");
        var c = await agents.FindConnectionAsync(r.MeetingId, connectionId, ct);
        var cursor = await agents.FindCursorAsync(r.MeetingId, r.ParticipantId, ct);
        if (c is null || c.Transport != AgentConnectionSession.ParticipantSequenceTransport || cursor?.CurrentConnectionId != c.ID || c.McpTransportBinding != transport.ToStorageBinding()
            || c.ConnectionGeneration != r.ConnectionGeneration || c.State != AgentConnectionState.Connected
            || c.LeaseExpiresAtUtc <= time.GetUtcNow()) throw new McpOperationException("connection_expired_reconnect");
        return c;
    }
    /// <summary>延长当前连接租约的有效期。</summary>
    /// <param name="c">当前连接。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>MCP连接。</returns>
    public async Task<McpConnection> RenewAsync(AgentConnectionSession c, CancellationToken ct)
    {
        await transactions.RunAsync(c.MeetingId, token =>
        {
            if (!c.Renew(c.BindingVersion, time.GetUtcNow(), LeaseSeconds)) throw new McpOperationException("connection_expired_reconnect");
            unitOfWork.RegisterEdit(c); return Task.FromResult(true);
        }, ct);
        var p = (await participants.ListAsync(c.MeetingId, ct)).Single(p => p.ID == c.ParticipantId);
        return await DescribeAsync(c, p, ct, issueProof: false);
    }
    /// <summary>读取会议和成员信息。</summary>
    /// <param name="c">当前连接。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>MCP会议信息。</returns>
    public async Task<McpMeetingInfo> InfoAsync(AgentConnectionSession c, CancellationToken ct)
    {
        var m = await meetings.FindActiveByIdAsync(c.MeetingId, ct) ?? throw new McpOperationException("meeting_not_found");
        var humanOnline = presence.GetOnline(m.ID).ToHashSet();
        var agentOnline = (await GetOnlineAsync(m.ID, ct)).ToHashSet();
        return new(m.ID, m.Name, m.Description, (await participants.ListAsync(m.ID, ct))
            .Select(p => new McpParticipant(p.ID, p.DisplayName, p.ParticipantType.ToString().ToLowerInvariant(),
                p.MembershipState.ToString().ToLowerInvariant(), p.MembershipState == MeetingMembershipState.Joined
                    && (p.ParticipantType == ParticipantType.Agent ? agentOnline.Contains(p.ID) : accounts.IsOnline(p.UserId) || humanOnline.Contains(p.ID)) ? "online" : "offline", p.UserId == m.CreatorUserId)).ToArray());
    }
    // The transport may close after a takeover. Only retire the exact binding observed by the caller.
    /// <summary>核对预期绑定并清理已经失效的会议连接。</summary>
    /// <param name="expected">本次核对依据的连接登记。</param>
    /// <param name="transportClosed">传输是否已关闭。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>预期绑定并清理已经失效的会议连接时为 true。</returns>
    public async Task<bool> ReconcileConnectionAsync(AgentConnectionRegistration expected,
        bool transportClosed = false, CancellationToken cancellationToken = default)
    {
        using var shared = await gate.AcquireSharedAsync(expected.MeetingId, cancellationToken);
        if (shared is null) return false;
        var participant = (await participants.ListAsync(expected.MeetingId, cancellationToken))
            .SingleOrDefault(item => item.ID == expected.ParticipantId);
        if (participant is null) return false;
        await using var lease = await joins.AcquireAsync(expected.MeetingId, participant.NormalizedDisplayName, cancellationToken);
        string? disconnectReason = null;
        var changed = await transactions.RunAsync(expected.MeetingId, async token =>
        {
            if (await meetings.FindActiveByIdAsync(expected.MeetingId, token) is null) return false;
            var connection = await agents.FindConnectionAsync(expected.MeetingId, expected.ConnectionSessionId, token);
            var cursor = await agents.FindCursorAsync(expected.MeetingId, expected.ParticipantId, token);
            if (connection?.Transport != AgentConnectionSession.ParticipantSequenceTransport || cursor is null
                || cursor.CurrentConnectionId != connection.ID || cursor.ConnectionGeneration != expected.ConnectionGeneration
                || Registration(connection) != expected || connection.State is not (AgentConnectionState.Activating or AgentConnectionState.Connected))
                return false;
            var now = time.GetUtcNow();
            string? reason = transportClosed ? "transport_closed" : null;
            if (reason is null && !registry.IsRegistered(expected.MeetingId, expected.ParticipantId, connection.ID, expected.TransportBinding))
                reason = "server_restart";
            if (reason is null && connection.State == AgentConnectionState.Connected && connection.LeaseExpiresAtUtc <= now)
                reason = "connection_lease_expired";
            if (reason is null) return false;
            disconnectReason = reason;
            var fence = new AgentConnectionFence(expected.MeetingId, expected.ParticipantId, connection.ID,
                connection.ConnectionGeneration, connection.BindingVersion, connection.McpTransportBinding);
            if (!await recovery.DisconnectAsync(fence, reason, now, token)) return false;
            unitOfWork.RegisterEdit(cursor);
            return true;
        }, cancellationToken);
        if (!changed) return false;
        registry.Retire(expected);
        await lease.DisposeAsync();
        shared.Dispose();
        var revision = await NotifyAsync(expected.MeetingId, expected.ParticipantId);
        if (tracker is not null)
        {
            var onlyIfNoWakeup = string.Equals(disconnectReason, "connection_lease_expired", StringComparison.Ordinal);
            await tracker.MarkOfflineAsync(expected.MeetingId, expected.ParticipantId, onlyIfNoWakeupChannel: onlyIfNoWakeup, minimumRevision: revision, CancellationToken.None);
        }
        return true;
    }

    /// <summary>断开当前 Agent 的传输绑定。</summary>
    /// <param name="c">当前连接。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>MCP确认回执。</returns>
    public async Task<McpAcknowledgement> DisconnectAsync(AgentConnectionSession c, CancellationToken ct)
    {
        await transactions.RunAsync(c.MeetingId, token => { c.DisconnectBinding(c.BindingVersion, "client_disconnected", time.GetUtcNow()); unitOfWork.RegisterEdit(c); return Task.FromResult(true); }, ct);
        registry.Retire(Registration(c));
        notifyAfterOperation = true;
        return new("disconnected");
    }
    /// <summary>让当前参会者退出会议。</summary>
    /// <param name="transport">传输会话。</param>
    /// <param name="connectionId">连接标识。</param>
    /// <param name="operationId">用于识别重复操作的标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>会议成员关系。</returns>
    public async Task<MeetingMembershipDto> LeaveAsync(McpTransportSessionKey transport, Guid connectionId, Guid operationId, CancellationToken ct)
    {
        if (operationId == Guid.Empty) throw new McpOperationException("validation_failed");
        if (!registry.TryGetRegistration(transport, out var r) || r.ConnectionSessionId != connectionId) throw new McpOperationException("connection_unavailable");
        using var exclusive = await gate.AcquireExclusiveMutationAsync(r.MeetingId, TimeSpan.FromSeconds(10), ct);
        if (exclusive is null) throw new McpOperationException("meeting_busy");
        var p = (await participants.ListAsync(r.MeetingId, ct)).SingleOrDefault(p => p.ID == r.ParticipantId) ?? throw new McpOperationException("meeting_not_found");
        await using var participantLock = await joins.AcquireAsync(r.MeetingId, p.NormalizedDisplayName, ct);
        var c = await ValidateAsync(transport, connectionId, ct);
        var result = await transactions.RunAsync(r.MeetingId, async token =>
        {
            var prior = await membershipLifecycle.FindLeaveAsync(r.MeetingId, p.ID, operationId, token);
            if (prior is not null) return new MeetingMembershipDto(p.ID, "left", prior.MembershipRevision);
            p.Leave();
            c.DisconnectBinding(c.BindingVersion, "membership_left", time.GetUtcNow());
            unitOfWork.RegisterEdit(c); unitOfWork.RegisterEdit(p); unitOfWork.RegisterAdd(MeetingLeaveOperation.Create(p, operationId));
            eventBus.Publish(new MembershipEnded(p, await participants.ListAsync(r.MeetingId, token), false));
            return new MeetingMembershipDto(p.ID, "left", p.MembershipRevision);
        }, ct);
        using (tracker?.SuppressTerminationOffline(r.MeetingId, p.ID))
            await termination.TerminateParticipantAsync(r.MeetingId, p.ID, ParticipantLeft.FactIdFor(r.MeetingId, p.ID, result.MembershipRevision), CancellationToken.None);
        await participantLock.DisposeAsync(); exclusive.Dispose();
        var revision = await NotifyAsync(r.MeetingId, p.ID);
        if (tracker is not null)
            await tracker.MarkOfflineAsync(r.MeetingId, p.ID, onlyIfNoWakeupChannel: false, minimumRevision: revision, CancellationToken.None);
        return result;
    }
    private async Task<McpConnection> DescribeAsync(AgentConnectionSession c, MeetingParticipant p, CancellationToken ct, bool issueProof = true)
        => new(c.ID, c.MeetingId, p.ID, p.DisplayName, c.ConnectionGeneration, c.LeaseExpiresAtUtc, issueProof ? await lifecycle.IssueProofAsync(c.MeetingId, p.ID, ct) : null);
    private async Task<long?> NotifyAsync(Guid meetingId, Guid participantId)
    {
        var snapshot = await activity.FindAsync(meetingId, participantId, CancellationToken.None);
        if (snapshot is not null) await notifier.NotifyAsync(snapshot, true, CancellationToken.None);
        return snapshot?.Revision;
    }
    /// <summary>根据连接的当前代次和版本生成绑定登记。</summary>
    /// <param name="c">当前连接。</param>
    /// <returns>Agent连接登记信息。</returns>
    public static AgentConnectionRegistration Registration(AgentConnectionSession c) => new(c.MeetingId, c.ParticipantId, c.ID, c.McpTransportBinding)
        { ConnectionGeneration = c.ConnectionGeneration, BindingVersion = c.BindingVersion };
}
