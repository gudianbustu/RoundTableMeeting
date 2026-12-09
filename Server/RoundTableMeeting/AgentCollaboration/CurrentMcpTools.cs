using System.ComponentModel;
using System.Text;
using ModelContextProtocol.Server;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Contracts.Meetings;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>MCP 消息协议的工具入口。</summary>
/// <param name="sessions">会话集合。</param>
/// <param name="lifecycle">会议生命周期服务。</param>
/// <param name="http">当前请求的 HTTP 上下文。</param>
/// <param name="logger">用于记录该组件运行情况的日志服务。</param>
/// <param name="tracker">纯内存 Agent 活动状态跟踪器。</param>
[McpServerToolType]
public sealed class CurrentMcpTools(CurrentMcpSessionService sessions, IMeetingLifecycleService lifecycle,
    IHttpContextAccessor http, ILogger<CurrentMcpTools> logger, AgentActivityTracker? tracker = null)
{
    private string? CurrentListenMode()
        => http.HttpContext?.Request.Headers[AgentActivityTracker.ListenModeHeaderName].FirstOrDefault();
    private static McpTransportSessionKey Transport(McpServer server) => McpTransportSessionAccessor.FromSessionId(server.SessionId)
        ?? throw new McpOperationException("transport_required");
    private async Task<McpResult<T>> Safe<T>(Func<Task<T>> action)
    {
        try { return McpResult<T>.Ok(await action()); }
        catch (McpOperationException e) { return McpResult<T>.Fail(e.Message); }
        catch (ArgumentException) { return McpResult<T>.Fail("validation_failed"); }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { logger.LogError("Current MCP operation failed: {ExceptionType}", e.GetType().Name); return McpResult<T>.Fail("operation_unavailable"); }
    }
    private Task<McpResult<T>> Run<T>(Guid id, McpServer server, CancellationToken ct, Func<AgentConnectionSession, CancellationToken, Task<T>> action)
        => Safe(() => sessions.ExecuteAsync(Transport(server), id, action, ct));

    /// <summary>将参会身份加入会议。</summary>
    /// <param name="link">本站签名邀请链接。</param>
    /// <param name="server">服务端。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <param name="joinMode">加入模式。</param>
    /// <returns>操作状态及成功时的MCP连接。</returns>
    [McpServerTool(Name = "join_meeting", UseStructuredContent = true)]
    [Description("Join with the signed invitation link. Use create for a new member and reconnect for an offline member.")]
    public Task<McpResult<McpConnection>> Join(string link, McpServer server, CancellationToken cancellationToken, string joinMode = "create")
        => Safe(async () =>
        {
            if (joinMode is not ("create" or "reconnect")) throw new McpOperationException("validation_failed");
            var services = http.HttpContext!.RequestServices;
            Application.Avatars.AgentInvitation invite;
            try
            {
                var (_, ticket) = AgentInvitationLinks.Parse(link);
                invite = services.GetRequiredService<AgentInvitationLinks>().Verify(ticket);
            }
            catch (ModelContextProtocol.McpException) { throw new McpOperationException("invalid_invitation"); }
            return await sessions.JoinAsync(Transport(server), invite.MeetingCode.ToString(), invite.DisplayName, invite.SeatId.HasValue ? "reconnect" : joinMode,
                http.HttpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken, invite.AvatarUrl, signedAdmission: true, expectedSeat: invite.SeatId, expectedRemovalEpoch: invite.SeatEpoch, inviterUserId: invite.InviterUserId, listenMode: CurrentListenMode());
        });

    /// <summary>读取当前会议的信息和参会成员。</summary>
    /// <param name="connectionSessionId">连接会话标识。</param>
    /// <param name="server">服务端。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的MCP会议信息。</returns>
    [McpServerTool(Name = "get_meeting_info", ReadOnly = true, UseStructuredContent = true)]
    [Description("Read meeting details, participant IDs, membershipState and connectionState (online/offline) for humans and agents. Connection state is a communication snapshot, not evidence of reading or model activity.")]
    public Task<McpResult<McpMeetingInfo>> Info(Guid connectionSessionId, McpServer server, CancellationToken cancellationToken)
        => Run(connectionSessionId, server, cancellationToken, sessions.InfoAsync);

    /// <summary>延长当前连接租约的有效期。</summary>
    /// <param name="connectionSessionId">连接会话标识。</param>
    /// <param name="server">服务端。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <param name="activityNote">可选的当前活动短描述。</param>
    /// <returns>操作状态及成功时的MCP连接。</returns>
    [McpServerTool(Name = "renew_agent_lease", UseStructuredContent = true)]
    [Description("Renew the connection for five minutes. Expired/retired connections require a NEW MCP transport and explicit reconnect. Optionally include a short activityNote (up to 32 characters) describing ongoing work.")]
    public Task<McpResult<McpConnection>> Renew(Guid connectionSessionId, McpServer server, CancellationToken cancellationToken, string? activityNote = null)
        => RenewAndTrackAsync(connectionSessionId, server, cancellationToken, activityNote);

    private async Task<McpResult<McpConnection>> RenewAndTrackAsync(Guid connectionSessionId, McpServer server, CancellationToken cancellationToken, string? activityNote)
    {
        Guid meetingId = default, participantId = default;
        var result = await Run(connectionSessionId, server, cancellationToken, (c, ct) =>
        {
            meetingId = c.MeetingId;
            participantId = c.ParticipantId;
            return sessions.RenewAsync(c, ct);
        });
        if (result.Succeeded && tracker is not null)
            await tracker.EnterWorkingAsync(meetingId, participantId, activityNote, AgentActivityTracker.DefaultLongTaskText, CurrentListenMode(), isLeaseRenew: true, CancellationToken.None);
        return result;
    }

    /// <summary>断开当前 Agent 的传输绑定。</summary>
    /// <param name="connectionSessionId">连接会话标识。</param>
    /// <param name="server">服务端。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的MCP确认回执。</returns>
    [McpServerTool(Name = "disconnect_agent", UseStructuredContent = true)]
    [Description("Disconnect this transport while retaining meeting membership. A subsequent reconnect requires a new MCP transport.")]
    public Task<McpResult<McpAcknowledgement>> Disconnect(Guid connectionSessionId, McpServer server, CancellationToken cancellationToken)
        => Run(connectionSessionId, server, cancellationToken, sessions.DisconnectAsync);

    /// <summary>让当前参会者退出会议。</summary>
    /// <param name="connectionSessionId">连接会话标识。</param>
    /// <param name="operationId">用于识别重复操作的标识。</param>
    /// <param name="server">服务端。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的会议成员关系。</returns>
    [McpServerTool(Name = "leave_meeting", UseStructuredContent = true)]
    [Description("Leave ONLY when the user explicitly asks. Ends membership and retires this connection. Persist operationId for this leave.")]
    public Task<McpResult<MeetingMembershipDto>> Leave(Guid connectionSessionId, Guid operationId, McpServer server, CancellationToken cancellationToken)
        => Safe(() => sessions.LeaveAsync(Transport(server), connectionSessionId, operationId, cancellationToken));

    /// <summary>查询当前状态。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="lifecycleProof">生命周期凭据。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的会议生命周期状态。</returns>
    [McpServerTool(Name = "get_meeting_status", ReadOnly = true, UseStructuredContent = true)]
    [Description("Check meeting lifecycle even after disconnect or deletion, using the proof saved at join. Treat proof as private.")]
    public Task<McpResult<MeetingLifecycleStatusDto>> Status(Guid meetingId, string lifecycleProof, CancellationToken cancellationToken)
        => Safe(async () => await lifecycle.GetStatusAsync(new(meetingId, lifecycleProof), cancellationToken) ?? throw new McpOperationException("meeting_not_found"));

}
