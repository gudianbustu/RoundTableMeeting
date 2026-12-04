using System.ComponentModel;
using System.Text;
using ModelContextProtocol.Server;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Contracts.Meetings;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>MCP 消息协议的工具入口。</summary>
/// <param name="inbox">服务端已按接收者登记的投递。</param>
/// <param name="discussion">会议讨论仓储。</param>
/// <param name="sessions">会话集合。</param>
/// <param name="history">消息历史消息服务。</param>
/// <param name="messages">消息追加消息服务。</param>
/// <param name="lookup">消息查询服务。</param>
/// <param name="attachments">附件服务。</param>
/// <param name="lifecycle">会议生命周期服务。</param>
/// <param name="scopes">服务为后台操作创建独立依赖注入作用域的工厂。</param>
/// <param name="http">当前请求的 HTTP 上下文。</param>
/// <param name="logger">用于记录该组件运行情况的日志服务。</param>
/// <param name="tickets">票据集合。</param>
/// <param name="tracker">纯内存 Agent 活动状态跟踪器。</param>
[McpServerToolType]
public sealed class CurrentMcpTools(Domain.Repositories.ISessionInboxRepository inbox, Domain.Repositories.IMeetingDiscussionRepository discussion, CurrentMcpSessionService sessions, IMessageHistoryService history,
    IMessageAppendService messages, IMessageLookupService lookup, IAttachmentService attachments,
    IMeetingLifecycleService lifecycle, IServiceScopeFactory scopes,
    IHttpContextAccessor http, ILogger<CurrentMcpTools> logger, McpTransferTickets tickets, AgentActivityTracker? tracker = null)
{
    private string? CurrentListenMode()
        => http.HttpContext?.Request.Headers[AgentActivityTracker.ListenModeHeaderName].FirstOrDefault();
    private static McpTransportSessionKey Transport(McpServer server) => McpTransportSessionAccessor.FromSessionId(server.SessionId)
        ?? throw new McpOperationException("transport_required");
    private async Task<McpResult<T>> Safe<T>(Func<Task<T>> action)
    {
        try { return McpResult<T>.Ok(await action()); }
        catch (McpOperationException e) { return McpResult<T>.Fail(e.Message); }
        catch (AttachmentOperationException e) { return McpResult<T>.Fail(e.Code); }
        catch (ArgumentException) { return McpResult<T>.Fail("validation_failed"); }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { logger.LogError("Current MCP operation failed: {ExceptionType}", e.GetType().Name); return McpResult<T>.Fail("operation_unavailable"); }
    }
    private Task<McpResult<T>> Run<T>(Guid id, McpServer server, CancellationToken ct, Func<AgentConnectionSession, CancellationToken, Task<T>> action)
        => Safe(() => sessions.ExecuteAsync(Transport(server), id, action, ct));
    private static T Data<T>(MessageOperationResult<T> result) => result.Status is MessageOperationStatus.Success or MessageOperationStatus.Created or MessageOperationStatus.Replayed
        ? result.Data! : throw new McpOperationException(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(result.Status.ToString()));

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
            return await sessions.JoinAsync(Transport(server), invite.MeetingCode.ToString(), invite.DisplayName, joinMode,
                http.HttpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken, invite.AvatarUrl, inviterUserId: invite.InviterUserId, listenMode: CurrentListenMode());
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

    /// <summary>从参会者的可见游标读取消息。</summary>
    /// <param name="connectionSessionId">连接会话标识。</param>
    /// <param name="server">服务端。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <param name="afterSequence">起始序号（不含）。</param>
    /// <param name="contentOffset">正文偏移量。</param>
    /// <param name="characterBudget">字符预算。</param>
    /// <param name="mentionsOnly">提及记录仅。</param>
    /// <returns>操作状态及成功时的MCP消息列表。</returns>
    [McpServerTool(Name = "read_messages", ReadOnly = true, UseStructuredContent = true)]
    [Description("Read only this participant's visible messages. Save nextCursor exactly, including contentOffset for partial messages. Positions are participant-local. Character budget counts Unicode scalars; mention offsets remain UTF-16 positions in the full original message. Never respond before a message is complete.")]
    public Task<McpResult<McpMessages>> Read(Guid connectionSessionId, McpServer server, CancellationToken cancellationToken,
        long afterSequence = 0, int contentOffset = 0, int characterBudget = 100000, bool mentionsOnly = false)
        => ReadAndTrackAsync(connectionSessionId, server, cancellationToken, afterSequence, contentOffset, characterBudget, mentionsOnly);

    private async Task<McpResult<McpMessages>> ReadAndTrackAsync(Guid connectionSessionId, McpServer server, CancellationToken cancellationToken,
        long afterSequence, int contentOffset, int characterBudget, bool mentionsOnly)
    {
        Guid meetingId = default, participantId = default;
        var result = await Run(connectionSessionId, server, cancellationToken, (c, ct) =>
        {
            meetingId = c.MeetingId;
            participantId = c.ParticipantId;
            return ReadCore(c, afterSequence, contentOffset, characterBudget, mentionsOnly, ct);
        });
        if (result.Succeeded && result.Data is { Items.Count: > 0 } data && tracker is not null)
            await tracker.OnMessagesDeliveredAsync(meetingId, participantId, data.Items.Select(i => i.Message), CurrentListenMode(), CancellationToken.None);
        return result;
    }

    internal async Task<McpMessages> ReadCore(AgentConnectionSession c, long after, int offset, int budget, bool mentionsOnly, CancellationToken ct)
    {
        if (after < 0 || offset < 0 || budget is < 1 or > 100000) throw new McpOperationException("validation_failed");
        if (mentionsOnly) after = Math.Max(after, await discussion.InboxStartAsync(c.MeetingId, c.ParticipantId, ct));
        var page = Data(await history.GetPageAsync(c.MeetingId, new(AfterSequence: after, Limit: 100), ct));
        var purposes = mentionsOnly ? await inbox.ReadPurposesAsync(c.MeetingId, c.ParticipantId, page.Items.Select(m => m.MessageId).ToArray(), ct) : null;
        var selected = new List<McpMessageFragment>(); var cursor = new McpReadCursor(after, offset); var remaining = budget;
        foreach (var visible in page.Items)
        {
            var purpose = purposes?.GetValueOrDefault(visible.MessageId);
            var message = purpose is null ? visible : visible with { OptionalAgentResponse = purpose == "OptionalResponse" };
            if (mentionsOnly && purpose is null)
            { if (cursor.ContentOffset != 0 && !message.DiscussionInterrupted) throw new McpOperationException("invalid_content_offset"); cursor = new(message.Sequence); continue; }
            var scalars = message.Content.EnumerateRunes().ToArray();
            var start = cursor.ContentOffset;
            if (start > scalars.Length) throw new McpOperationException("invalid_content_offset");
            if (remaining == 0 && scalars.Length > start) break;
            var count = Math.Min(remaining, scalars.Length - start);
            var text = new StringBuilder(); for (var i = start; i < start + count; i++) text.Append(scalars[i].ToString());
            var complete = start + count == scalars.Length;
            selected.Add(new(message with { Content = text.ToString() }, start, scalars.Length, complete) { DiscussionTopicId = message.DiscussionTopicId });
            remaining -= count;
            cursor = complete ? new(message.Sequence) : new(cursor.AfterSequence, start + count);
            if (!complete) break;
        }
        if (page.Items.Count == 0 && offset != 0) throw new McpOperationException("invalid_content_offset");
        var more = cursor.ContentOffset != 0 || page.HasMoreAfter || page.Items.Any(m => m.Sequence > cursor.AfterSequence);
        return new(selected, cursor, page.VisibleThroughSequence, more, selected.Count == 0 ? "idle" : "messages");
    }

    /// <summary>等待当前会议中可见的消息或状态变化。</summary>
    /// <param name="connectionSessionId">连接会话标识。</param>
    /// <param name="server">服务端。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <param name="afterSequence">起始序号（不含）。</param>
    /// <param name="contentOffset">正文偏移量。</param>
    /// <param name="characterBudget">字符预算。</param>
    /// <param name="timeoutSeconds">超时秒数。</param>
    /// <param name="mentionsOnly">提及记录仅。</param>
    /// <returns>操作状态及成功时的MCP消息列表。</returns>
    [McpServerTool(Name = "wait_messages", UseStructuredContent = true)]
    [Description("Bounded wait for explicit public mentions or incoming private messages by default. idle means keep waiting, not leave. Pass and persist nextCursor, including offset. Each wait renews the five-minute connection lease. Use renew_agent_lease during longer work. Messages with optionalAgentResponse=true invite a voluntary reply; skip when you have nothing to add.")]
    public Task<McpResult<McpMessages>> Wait(Guid connectionSessionId, McpServer server, CancellationToken cancellationToken,
        long afterSequence = 0, int contentOffset = 0, int characterBudget = 100000, int timeoutSeconds = 25, bool mentionsOnly = true)
        => Safe(async () =>
        {
            if (timeoutSeconds is < 1 or > 60) throw new McpOperationException("validation_failed");
            var transport = Transport(server); var until = DateTimeOffset.UtcNow.AddSeconds(timeoutSeconds);
            var listenMode = CurrentListenMode();
            var conn = await sessions.ExecuteAsync(transport, connectionSessionId, sessions.RenewAsync, cancellationToken);
            if (tracker is not null)
                await tracker.EnterWaitAsync(conn.MeetingId, conn.ParticipantId, listenMode, cancellationToken);
            var cursor = new McpReadCursor(afterSequence, contentOffset);
            while (true)
            {
                await using var scope = scopes.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<CurrentMcpSessionService>();
                var tools = ActivatorUtilities.CreateInstance<CurrentMcpTools>(scope.ServiceProvider);
                var result = await service.ExecuteAsync(transport, connectionSessionId,
                    (c, ct) => tools.ReadCore(c, cursor.AfterSequence, cursor.ContentOffset, characterBudget, mentionsOnly, ct), cancellationToken);
                if (mentionsOnly && result.Items.FirstOrDefault() is { Message.OptionalAgentResponse: true } first
                    && first.DiscussionTopicId.HasValue && first.DiscussionTopicId != first.Message.MessageId)
                {
                    var now = DateTimeOffset.UtcNow;
                    var deadline = first.Message.CreatedAt.AddMilliseconds(750);
                    var delay = (deadline < until ? deadline : until) - now;
                    if (delay > TimeSpan.Zero)
                    {
                        await Task.Delay(delay, cancellationToken);
                        result = await service.ExecuteAsync(transport, connectionSessionId,
                            (c, ct) => tools.ReadCore(c, cursor.AfterSequence, cursor.ContentOffset, characterBudget, mentionsOnly, ct), cancellationToken);
                        if (tracker is not null && result.Items.Count > 0)
                            await tracker.OnMessagesDeliveredAsync(conn.MeetingId, conn.ParticipantId, result.Items.Select(i => i.Message), listenMode, CancellationToken.None);
                        return result;
                    }
                }
                if (result.Items.Count > 0 || DateTimeOffset.UtcNow >= until)
                {
                    if (tracker is not null && result.Items.Count > 0)
                        await tracker.OnMessagesDeliveredAsync(conn.MeetingId, conn.ParticipantId, result.Items.Select(i => i.Message), listenMode, CancellationToken.None);
                    return result;
                }
                cursor = result.NextCursor;
                await Task.Delay(300, cancellationToken);
            }
        });

    /// <summary>发送请求。</summary>
    /// <param name="connectionSessionId">连接会话标识。</param>
    /// <param name="request">提交消息请求。</param>
    /// <param name="server">服务端。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的消息。</returns>
    [McpServerTool(Name = "send_message", Idempotent = true, UseStructuredContent = true)]
    [Description("Send public or private text, attachments, or reply. Persist a new clientSubmissionId BEFORE calling; retry the exact payload with that same UUID after uncertain outcomes. Set replyToMessageId to the message that prompted your reply. After a free discussion is interrupted this is required for ordinary unaddressed public Agent messages. On discussion_ended discard the draft and resume waiting. visibility is public or private; private requires recipientParticipantId. MentionCandidates use explicit participant IDs and UTF-16 text offsets; plain @ text alone is not a mention.")]
    public Task<McpResult<MessageDto>> Send(Guid connectionSessionId, SubmitMessageRequest request, McpServer server, CancellationToken cancellationToken)
        => SendAndTrackAsync(connectionSessionId, request, server, cancellationToken);

    private async Task<McpResult<MessageDto>> SendAndTrackAsync(Guid connectionSessionId, SubmitMessageRequest request, McpServer server, CancellationToken cancellationToken)
    {
        Guid meetingId = default, participantId = default;
        var result = await Run(connectionSessionId, server, cancellationToken, async (c, ct) =>
        {
            meetingId = c.MeetingId;
            participantId = c.ParticipantId;
            return Data(await messages.AppendHumanAsync(c.MeetingId, request, ct));
        });
        if (result.Succeeded && tracker is not null)
            await tracker.ReturnToBaselineAsync(meetingId, participantId, CancellationToken.None);
        return result;
    }

    /// <summary>按消息标识读取当前参会者可见的消息。</summary>
    /// <param name="connectionSessionId">连接会话标识。</param>
    /// <param name="messageId">消息标识。</param>
    /// <param name="server">服务端。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的消息。</returns>
    [McpServerTool(Name = "get_message", ReadOnly = true, UseStructuredContent = true)]
    [Description("Read one visible message by ID. Invisible private messages return message_not_found.")]
    public Task<McpResult<MessageDto>> GetMessage(Guid connectionSessionId, Guid messageId, McpServer server, CancellationToken cancellationToken)
        => Run(connectionSessionId, server, cancellationToken, async (c, ct) => Data(await lookup.GetMessageAsync(c.MeetingId, messageId, ct)));

    /// <summary>核对指定客户端提交的状态。</summary>
    /// <param name="connectionSessionId">连接会话标识。</param>
    /// <param name="clientSubmissionId">客户端为本次提交分配的幂等标识。</param>
    /// <param name="server">服务端。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的提交状态。</returns>
    [McpServerTool(Name = "get_submission", ReadOnly = true, UseStructuredContent = true)]
    [Description("Resolve an uncertain send using your persisted clientSubmissionId.")]
    public Task<McpResult<SubmissionStatusDto>> Submission(Guid connectionSessionId, Guid clientSubmissionId, McpServer server, CancellationToken cancellationToken)
        => Run(connectionSessionId, server, cancellationToken, async (c, ct) => Data(await lookup.GetSubmissionAsync(c.MeetingId, clientSubmissionId, ct)));

    /// <summary>列出会议中可见的附件。</summary>
    /// <param name="connectionSessionId">连接会话标识。</param>
    /// <param name="server">服务端。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <param name="beforeSequence">上界序号（不含）。</param>
    /// <param name="scope">查询或投递的会话范围。</param>
    /// <param name="peerParticipantId">对端参会者标识。</param>
    /// <returns>操作状态及成功时的附件分页。</returns>
    [McpServerTool(Name = "list_attachments", ReadOnly = true, UseStructuredContent = true)]
    [Description("List visible shared attachment metadata; scope all/public/private. Use prepare_attachment_transfer to transfer bytes.")]
    public Task<McpResult<AttachmentPageDto>> ListAttachments(Guid connectionSessionId, McpServer server, CancellationToken cancellationToken, long? beforeSequence = null, string scope = "all", Guid? peerParticipantId = null)
        => Run(connectionSessionId, server, cancellationToken, (c, ct) => attachments.ListAsync(c.MeetingId, new(BeforeSequence: beforeSequence, Limit: 50, Scope: scope, PeerParticipantId: peerParticipantId), ct));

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

    /// <summary>为会议附件传输签发票据。</summary>
    /// <param name="connectionSessionId">连接会话标识。</param>
    /// <param name="direction">操作或传输的方向。</param>
    /// <param name="server">服务端。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <param name="attachmentId">附件标识。</param>
    /// <returns>操作状态及成功时的MCP传输票据。</returns>
    [McpServerTool(Name = "prepare_attachment_transfer", UseStructuredContent = true)]
    [Description("Get a five-minute HTTP transfer ticket. Resolve relative URL against the MCP server origin. Send Bearer token in Authorization header, never URL. Upload: POST raw bytes with URL-encoded name and uploadRequestId query parameters. Persist uploadRequestId and reuse only for identical bytes/name. Download: GET with attachmentId supplied here. No arbitrary server paths or remote URL fetching. Tickets fail after disconnect/takeover/leave. At most 16 tickets per connection per five minutes.")]
    public Task<McpResult<McpTransferTicket>> Transfer(Guid connectionSessionId, string direction, McpServer server, CancellationToken cancellationToken, Guid? attachmentId = null)
        => TransferAndTrackAsync(connectionSessionId, direction, server, cancellationToken, attachmentId);

    private async Task<McpResult<McpTransferTicket>> TransferAndTrackAsync(Guid connectionSessionId, string direction, McpServer server, CancellationToken cancellationToken, Guid? attachmentId)
    {
        Guid meetingId = default, participantId = default;
        var result = await Run(connectionSessionId, server, cancellationToken, (c, ct) =>
        {
            if (direction is not ("upload" or "download") || direction == "download" && (!attachmentId.HasValue || attachmentId == Guid.Empty)
                || direction == "upload" && attachmentId.HasValue) throw new McpOperationException("validation_failed");
            meetingId = c.MeetingId;
            participantId = c.ParticipantId;
            return Task.FromResult(tickets.Issue(Transport(server), c.ID, direction == "upload" ? "POST" : "GET", attachmentId));
        });
        if (result.Succeeded && tracker is not null)
            await tracker.EnterWorkingAsync(meetingId, participantId, null, AgentActivityTracker.DefaultAttachmentTransferText, CurrentListenMode(), isLeaseRenew: false, CancellationToken.None);
        return result;
    }
}
