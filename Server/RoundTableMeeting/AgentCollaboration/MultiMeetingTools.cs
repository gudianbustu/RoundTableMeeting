using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Microsoft.AspNetCore.WebUtilities;

namespace RoundTableMeeting.AgentCollaboration;

// Site-wide tool configuration; the private room handle also works after a transport reconnect.
/// <summary>MCP 会话中的多房间参会操作。</summary>
/// <param name="scopes">服务为后台操作创建独立依赖注入作用域的工厂。</param>
/// <param name="directory">目录。</param>
/// <param name="address">地址。</param>
/// <param name="protection">业务数据保护器Provider。</param>
/// <param name="peers">用于跨站调用的传输服务。</param>
/// <param name="localSite">本地站点。</param>
/// <param name="pathBase">路径基础。</param>
/// <param name="clock">用于限制收件等待时长的时钟。</param>
/// <param name="httpAccessor">HTTP 上下文访问器。</param>
public sealed class MultiMeetingTools(IServiceScopeFactory scopes, string directory, string? address, IDataProtectionProvider protection, PeerTransport peers, Uri localSite, string pathBase, TimeProvider clock, IHttpContextAccessor? httpAccessor = null)
{
    private readonly byte[] admissionSecret = RandomNumberGenerator.GetBytes(32);
    private readonly IDataProtector handles = protection.CreateProtector("RoundTableMeeting.ShortRoom.v1");
    private readonly string handleDirectory = Path.Combine(directory, "mcp-inbox", "room-handles");
    private sealed record RemoteRoom(string Site, string Handle);
    private sealed record RoomBinding(Identity? Member = null, RemoteRoom? Remote = null);

    internal static MultiMeetingTools ForRequest(HttpContext http)
    {
        var services = http.RequestServices;
        var db = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<RoundTableMeeting.Repository.Sqlite.Configuration.SqliteDatabaseOptions>>().Value.ConnectionString;
        var directory = RoundTableMeeting.Repository.Sqlite.Configuration.SqlitePathResolver.GetDatabaseDirectory(
            RoundTableMeeting.Repository.Sqlite.Configuration.SqlitePathResolver.NormalizeConnectionString(db));
        var request = http.Request;
        var local = PeerTransport.Normalize($"{request.Scheme}://{request.Host}{request.PathBase}/");
        return new(services.GetRequiredService<IServiceScopeFactory>(), directory, http.Connection.RemoteIpAddress?.ToString(),
            services.GetRequiredService<IDataProtectionProvider>(), services.GetRequiredService<PeerTransport>(), local, request.PathBase.Value ?? "",
            services.GetRequiredService<TimeProvider>(), services.GetService<IHttpContextAccessor>());
    }

    private string? CurrentListenMode()
        => httpAccessor?.HttpContext?.Request.Headers[AgentActivityTracker.ListenModeHeaderName].FirstOrDefault();

    private string HandlePath(byte[] token) => Path.Combine(handleDirectory, Convert.ToHexString(SHA256.HashData(token)));

    private string IssueHandle(RoomBinding binding, Guid sessionId)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(binding);
        // The admission secret is session-scoped. Identical retries derive the same 128-bit handle.
        var token = HMACSHA256.HashData(sessionId.ToByteArray(), payload)[..16];
        var room = WebEncoders.Base64UrlEncode(token);
        var path = HandlePath(token);
        Directory.CreateDirectory(handleDirectory);
        if (File.Exists(path)) return room;
        var temporary = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(temporary, handles.CreateProtector(room).Protect(payload));
            try { File.Move(temporary, path); }
            catch (IOException) when (File.Exists(path)) { /* Concurrent admission stored the same binding. */ }
        }
        finally { File.Delete(temporary); }
        return room;
    }

    private RoomBinding ReadBinding(string room)
    {
        if (room is not { Length: 22 }) throw new McpException("invalid_room");
        try
        {
            var token = WebEncoders.Base64UrlDecode(room);
            if (WebEncoders.Base64UrlEncode(token) != room) throw new FormatException();
            var payload = handles.CreateProtector(room).Unprotect(File.ReadAllBytes(HandlePath(token)));
            return JsonSerializer.Deserialize<RoomBinding>(payload) ?? throw new JsonException();
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or CryptographicException or FormatException or JsonException)
        { throw new McpException("invalid_room"); }
    }

    private Task<T> Route<T>(string room, string operation, PeerCommand args, Func<SimpleMeetingTools, Task<T>> local, CancellationToken ct)
    {
        var binding = ReadBinding(room);
        return binding.Remote is { } remote
            ? peers.Call<T>(remote.Site, operation, args with { Room = remote.Handle, ListenMode = args.ListenMode ?? CurrentListenMode() }, ct)
            : local(Bind(binding.Member!));
    }

    private sealed record Identity(Guid Code, string Name, Guid Key, string AvatarUrl, long RemovalEpoch = 0, Guid? ParticipantId = null, Guid? InviterUserId = null);

    private SimpleMeetingTools Bind(Identity id) => new(scopes, directory, address, id.Code.ToString(), id.Name, id.Key, id.RemovalEpoch, id.AvatarUrl, id.ParticipantId, id.InviterUserId);

    internal SimpleMeetingTools Local(string room) => Bind(ReadBinding(room).Member ?? throw new McpException("invalid_room"));

    /// <summary>准入结果。</summary>
    /// <param name="State">状态。</param>
    /// <param name="Room">房间。</param>
    /// <param name="Guide">使用说明。</param>
    public sealed record Admission(string State, string Room, string? Guide = null)
    {
        /// <summary>用于宿主确认当前获准身份的成员标识。</summary>
        public Guid? ParticipantId { get; init; }
        /// <summary>插件唤醒模式下签发私有 room 的 MCP 入口站点，供监听器核对已配置的地址。</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? WakeSite { get; init; }
    }

    /// <summary>根据邀请进入会议并绑定房间。</summary>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>准入结果。</returns>
    /// <param name="link">完整签名邀请链接。</param>
    [McpServerTool(Name = "attend")]
    [Description("Join using the complete private invitation link. Keep the returned room and follow its guide.")]
    public async Task<Admission> AttendLink(string link, CancellationToken ct)
    {
        var (site, ticket) = AgentInvitationLinks.Parse(link);
        var step = QueryHelpers.ParseQuery(new Uri(link).Query).GetValueOrDefault("step").ToString();
        if (step is not ("" or "next" or "plugin")) throw new McpException("invalid_invitation_step");
        // Retries on this MCP session reuse the connection. A new host must pass the offline check.
        var sessionHash = HMACSHA256.HashData(admissionSecret, System.Text.Encoding.UTF8.GetBytes(ticket));
        var sessionId = new Guid(sessionHash.AsSpan(0, 16));
        var listenMode = CurrentListenMode();
        Admission admission;
        if (site == localSite || site == peers.PublicSite) admission = await AttendSigned(ticket, sessionId, ct, listenMode);
        else
        {
            var admitted = await peers.Call<Admission>(site.AbsoluteUri, "attend", new(SignedInvitation: ticket, AdmissionSession: sessionId, ListenMode: listenMode), ct);
            admission = admitted with { Room = IssueHandle(new(Remote: new(site.AbsoluteUri, admitted.Room)), sessionId) };
        }
        return step == "plugin" ? admission with { Guide = AgentWakeController.Guide, WakeSite = (peers.PublicSite ?? localSite).AbsoluteUri } : admission;
    }

    internal Task<SimpleMeetingTools.Delivery> ReadInbox(string room, bool wait, CancellationToken ct, string? listenMode = null)
    {
        var binding = ReadBinding(room);
        Func<CancellationToken, Task<SimpleMeetingTools.Delivery>> poll = binding.Remote is { } remote
            ? token => peers.Call<SimpleMeetingTools.Delivery>(remote.Site, "poll", new(Room: remote.Handle, ListenMode: listenMode), token)
            : token => Bind(binding.Member!).Poll(token, listenMode);
        return wait ? SimpleMeetingTools.WaitForMessage(poll, clock, ct) : poll(ct);
    }

    internal Task<Admission> AttendSigned(string ticket, Guid sessionId, CancellationToken ct, string? listenMode = null)
    {
        using var scope = scopes.CreateScope();
        var invite = scope.ServiceProvider.GetRequiredService<AgentInvitationLinks>().Verify(ticket);
        return AttendLocal(new(invite.MeetingCode, invite.DisplayName, sessionId, AvatarUrl: invite.AvatarUrl, InviterUserId: invite.InviterUserId), ct, listenMode);
    }

    private async Task<Admission> AttendLocal(Identity id, CancellationToken ct, string? listenMode = null)
    {
        var session = Bind(id);
        await session.Attend(ct, listenMode);
        return new("joined", IssueHandle(new(Member: id with { RemovalEpoch = session.AdmissionEpoch, ParticipantId = session.AdmittedParticipantId }), id.Key), NativeMeetingGuide.Text)
            { ParticipantId = session.AdmittedParticipantId };
    }

    /// <summary>返回当前房间的下一次可处理投递。</summary>
    /// <param name="room">本次等待的私有房间句柄。</param>
    /// <param name="waitAttempt">本次调用编号，与消息确认独立。</param>
    /// <param name="ct">取消等待的令牌。</param>
    /// <returns>房间投递和下一次调用的建议编号。</returns>
    [McpServerTool(Name = "next")]
    [Description("Wait in one room. Start with waitAttempt=0 and normally copy nextWaitAttempt. After a lost response you can reuse the previous input. Use the same room to reply or skip the pending message. Keep attending after each task or topic. An available delivery returns immediately. An idle call waits up to 30 minutes.")]
    public async Task<SimpleMeetingTools.Delivery> Next(string room, int waitAttempt, CancellationToken ct)
    {
        SimpleMeetingTools.Delivery delivery;
        try
        {
            delivery = await ReadInbox(room, true, ct, CurrentListenMode());
        }
        catch (McpException e) { delivery = new("room_error", Error: e.Message); }
        // DSH 和 ZCode 可能把参数相同的连续 next 调用判为重复循环。递增建议编号，让宿主下次调用时能改变参数。
        // 服务端允许重用旧编号，以便响应丢失后重试；消息确认独立于此编号。
        return delivery with { NextWaitAttempt = waitAttempt == int.MaxValue ? 0 : waitAttempt + 1 };
    }

    /// <summary>暂存长文本草稿的一个分片。</summary>
    /// <param name="room">房间。</param>
    /// <param name="draftId">草稿标识。</param>
    /// <param name="index">索引。</param>
    /// <param name="partCount">分片数量。</param>
    /// <param name="totalBytes">完整内容的字节数。</param>
    /// <param name="content">消息正文。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>文本分片回执。</returns>
    [McpServerTool(Name = "stage_text_part")]
    [Description("Privately stage one UTF-8 segment before publishing a long message. Use the same draftId UUID, partCount and totalBytes each time. Zero-based index; at most 262144 bytes per part. Retry with identical content.")]
    public Task<TextPartReceipt> StageTextPart(string room, Guid draftId, int index, int partCount, long totalBytes, string content, CancellationToken ct)
        => Route(room, "stage_text_part", new(DraftId: draftId, PartIndex: index, PartCount: partCount, TotalBytes: totalBytes, Content: content),
            tool => tool.StageTextPart(draftId, index, partCount, totalBytes, content, ct), ct);

    /// <summary>合并暂存的文本分片并提交消息。</summary>
    /// <param name="room">房间。</param>
    /// <param name="draftId">草稿标识。</param>
    /// <param name="destination">目的地。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="recipientParticipantId">接收者参会者标识。</param>
    /// <param name="recipientDisplayName">接收者显示名。</param>
    /// <param name="messageId">消息标识。</param>
    /// <param name="replyToMessageId">被回复的消息标识。</param>
    /// <param name="attachmentIds">随消息提交的附件标识列表。</param>
    /// <returns>合并暂存的文本分片并提交消息后返回的文本。</returns>
    [McpServerTool(Name = "submit_staged_text")]
    [Description("Publish all staged parts once. The draftId is the submission ID. Set destination to public, private (one recipient), or reply (pending messageId and optional replyToMessageId). Retry with identical parameters.")]
    public Task<string> SubmitStagedText(string room, Guid draftId, string destination, CancellationToken ct,
        Guid? recipientParticipantId = null, string? recipientDisplayName = null, Guid? messageId = null, Guid? replyToMessageId = null, Guid[]? attachmentIds = null)
        => Route(room, "submit_staged_text", new(DraftId: draftId, Destination: destination, RecipientParticipantId: recipientParticipantId,
            RecipientDisplayName: recipientDisplayName, MessageId: messageId ?? Guid.Empty, ReplyToMessageId: replyToMessageId, AttachmentIds: attachmentIds),
            tool => tool.SubmitStagedText(draftId, destination, recipientParticipantId, recipientDisplayName, messageId, replyToMessageId, attachmentIds, ct), ct);

    /// <summary>按字节偏移读取指定消息的正文片段。</summary>
    /// <param name="room">房间。</param>
    /// <param name="messageId">消息标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="offsetBytes">从内容起始处计算的字节偏移量。</param>
    /// <param name="limitBytes">单次读取的最大字节数。</param>
    /// <returns>消息文本分页。</returns>
    [McpServerTool(Name = "read_message_text", ReadOnly = true)]
    [Description("Read the full UTF-8 text behind a visible long message. Start at offsetBytes 0 and reuse nextByteOffset until null. limitBytes accepts 4 through 65536.")]
    public Task<MessageTextPage> ReadMessageText(string room, Guid messageId, CancellationToken ct, long offsetBytes = 0, int limitBytes = 16384)
        => Route(room, "read_message_text", new(MessageId: messageId, OffsetBytes: offsetBytes, LimitBytes: limitBytes),
            tool => tool.ReadMessageText(messageId, offsetBytes, limitBytes, ct), ct);

    /// <summary>修改当前参会者在房间中的显示名。</summary>
    /// <param name="room">房间。</param>
    /// <param name="displayName">显示名。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>修改当前参会者在房间中的显示名后返回的文本。</returns>
    [McpServerTool(Name = "rename_self")]
    [Description("Change only your own display name in this room. Your participant ID, private conversations and room remain valid.")]
    public Task<string> RenameSelf(string room, string displayName, CancellationToken ct)
        => Route(room, "rename_self", new(DisplayName: displayName), tool => tool.RenameSelf(displayName, ct), ct);

    /// <summary>列出当前会议的参会者。</summary>
    /// <param name="room">房间。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>MCP会议信息。</returns>
    [McpServerTool(Name = "list_participants", ReadOnly = true)]
    [Description("List all participants in this room, including silent members. Membership and online connection state are separate snapshots.")]
    public Task<McpMeetingInfo> ListParticipants(string room, CancellationToken ct)
        => Route(room, "list_participants", new(), tool => tool.ListParticipants(ct), ct);

    /// <summary>分页读取当前房间的可见消息。</summary>
    /// <param name="room">房间。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="beforeSequence">上界序号（不含）。</param>
    /// <param name="limit">最大返回条数。</param>
    /// <returns>消息分页。</returns>
    [McpServerTool(Name = "history")]
    [Description("On demand, read earlier context in this room. Omit beforeSequence for the latest page. This does not consume pending messages.")]
    public Task<Abstraction.Contracts.RealtimeChat.MessagePageDto> History(string room, CancellationToken ct, long? beforeSequence = null, int limit = 5)
        => Route(room, "history", new(BeforeSequence: beforeSequence, Limit: limit), tool => tool.History(ct, beforeSequence, limit), ct);

    /// <summary>回复已投递的消息。</summary>
    /// <param name="room">房间。</param>
    /// <param name="messageId">消息标识。</param>
    /// <param name="content">消息正文。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="attachmentIds">随消息提交的附件标识列表。</param>
    /// <param name="replyToMessageId">被回复的消息标识。</param>
    /// <returns>回复已投递的消息后返回的文本。</returns>
    [McpServerTool(Name = "reply")]
    [Description("Keep messageId from the pending delivery. To answer a specific contribution in a free discussion, pass its ID as replyToMessageId (from discussionContext or history). On discussion_ended discard the draft and call next.")]
    public Task<string> Reply(string room, Guid messageId, string content, CancellationToken ct, Guid[]? attachmentIds = null, Guid? replyToMessageId = null)
        => Route(room, "reply", new(MessageId: messageId, Content: content, AttachmentIds: attachmentIds, ReplyToMessageId: replyToMessageId), tool => tool.Reply(messageId, content, ct, attachmentIds, replyToMessageId), ct);

    /// <summary>向会议发送公开消息。</summary>
    /// <param name="room">房间。</param>
    /// <param name="clientSubmissionId">客户端为本次提交分配的幂等标识。</param>
    /// <param name="content">消息正文。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="attachmentIds">随消息提交的附件标识列表。</param>
    /// <returns>向会议发送公开消息对应的标识。</returns>
    [McpServerTool(Name = "send_public_message")]
    [Description("Post a new public message visible to everyone in this meeting, independently of pending deliveries. Use a fresh clientSubmissionId UUID per message and reuse it with the same payload on retry. Returns the message ID.")]
    public Task<Guid> SendPublicMessage(string room, Guid clientSubmissionId, string content, CancellationToken ct, Guid[]? attachmentIds = null)
        => Route(room, "send_public_message", new(ClientSubmissionId: clientSubmissionId, Content: content, AttachmentIds: attachmentIds),
            tool => tool.SendPublicMessage(clientSubmissionId, content, ct, attachmentIds), ct);

    /// <summary>向指定参会者发送私聊消息。</summary>
    /// <param name="room">房间。</param>
    /// <param name="clientSubmissionId">客户端为本次提交分配的幂等标识。</param>
    /// <param name="content">消息正文。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="recipientParticipantId">接收者参会者标识。</param>
    /// <param name="recipientDisplayName">接收者显示名。</param>
    /// <param name="attachmentIds">随消息提交的附件标识列表。</param>
    /// <returns>向指定参会者发送私聊消息对应的标识。</returns>
    [McpServerTool(Name = "send_private_message")]
    [Description("Start a private message in this room. Specify exactly one of recipientParticipantId or recipientDisplayName (exact meeting nickname). Save a new clientSubmissionId UUID per message; retry with the same UUID and payload. Returns the message ID without consuming any pending delivery.")]
    public Task<Guid> SendPrivateMessage(string room, Guid clientSubmissionId, string content, CancellationToken ct,
        Guid? recipientParticipantId = null, string? recipientDisplayName = null, Guid[]? attachmentIds = null)
        => Route(room, "send_private_message", new(ClientSubmissionId: clientSubmissionId, Content: content,
            RecipientParticipantId: recipientParticipantId, RecipientDisplayName: recipientDisplayName, AttachmentIds: attachmentIds),
            tool => tool.SendPrivateMessage(clientSubmissionId, content, ct, recipientParticipantId, recipientDisplayName, attachmentIds), ct);

    /// <summary>跳过当前待处理消息。</summary>
    /// <param name="room">房间。</param>
    /// <param name="messageId">消息标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>跳过当前待处理消息后返回的文本。</returns>
    [McpServerTool(Name = "skip")]
    [Description("Skip the pending message in this room only.")]
    public Task<string> Skip(string room, Guid messageId, CancellationToken ct) => Route(room, "skip", new(MessageId: messageId), tool => tool.Skip(messageId, ct), ct);

    /// <summary>为会议附件传输签发票据。</summary>
    /// <param name="room">房间。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="attachmentId">附件标识。</param>
    /// <returns>MCP传输票据。</returns>
    [McpServerTool(Name = "attachment_transfer")]
    [Description("Request a transfer ticket for this room only. Download via GET using attachmentId, or upload via POST with name and uploadRequestId; use bearerToken in Authorization at this origin.")]
    public async Task<McpTransferTicket> Transfer(string room, CancellationToken ct, Guid? attachmentId = null)
    {
        var binding = ReadBinding(room);
        if (binding.Remote is not { } remote) return await Bind(binding.Member!).Transfer(ct, attachmentId);
        var ticket = await peers.Call<McpTransferTicket>(remote.Site, "transfer", new(Room: remote.Handle, AttachmentId: attachmentId), ct);
        return peers.WrapTicket(remote.Site, ticket, pathBase);
    }

    /// <summary>让当前参会者退出会议。</summary>
    /// <param name="room">房间。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>让当前参会者退出会议后返回的文本。</returns>
    [McpServerTool(Name = "leave")]
    [Description("On explicit request, leave only the specified room. Continue waiting in other rooms.")]
    public Task<string> Leave(string room, CancellationToken ct) => Route(room, "leave", new(), tool => tool.Leave(ct), ct);
}
