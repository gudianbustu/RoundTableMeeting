using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using RoundTableMeeting.Domain.Entities;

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
/// <param name="httpAccessor">HTTP 上下文访问器。</param>
public sealed class MultiMeetingTools(IServiceScopeFactory scopes, string directory, string? address, IDataProtectionProvider protection, PeerTransport peers, Uri localSite, string pathBase, IHttpContextAccessor? httpAccessor = null)
{
    private readonly IDataProtector handles = protection.CreateProtector("RoundTableMeeting.MultiMeeting.Room.v1");
    private int rotation;
    private sealed record RemoteRoom(string Site, string Handle);
    private readonly IDataProtector routes = protection.CreateProtector("RoundTableMeeting.PeerRoom.v1", directory);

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
            services.GetService<IHttpContextAccessor>());
    }

    private string? CurrentListenMode()
        => httpAccessor?.HttpContext?.Request.Headers[AgentActivityTracker.ListenModeHeaderName].FirstOrDefault();

    private RemoteRoom? Remote(string room)
    {
        if (string.IsNullOrEmpty(room)) throw new McpException("invalid_room");
        if (!room.StartsWith("f1.", StringComparison.Ordinal)) return null;
        try { return JsonSerializer.Deserialize<RemoteRoom>(routes.Unprotect(room[3..])) ?? throw new JsonException(); }
        catch (Exception e) when (e is CryptographicException or FormatException or JsonException)
        { throw new McpException("invalid_room"); }
    }

    private Task<T> Route<T>(string room, string operation, PeerCommand args, Func<SimpleMeetingTools, Task<T>> local, CancellationToken ct)
        => Remote(room) is { } remote
            ? peers.Call<T>(remote.Site, operation, args with { Room = remote.Handle, ListenMode = args.ListenMode ?? CurrentListenMode() }, ct)
            : local(Resolve(room));


    private sealed record Identity(Guid Code, string Name, Guid Key, long RemovalEpoch = 0);

    private SimpleMeetingTools Bind(Identity id) => new(scopes, directory, address, id.Code.ToString(), id.Name, id.Key, id.RemovalEpoch);

    private SimpleMeetingTools Resolve(string room)
    {
        try
        {
            var id = JsonSerializer.Deserialize<Identity>(handles.Unprotect(room))!;
            return Bind(id);
        }
        catch (Exception e) when (e is CryptographicException or FormatException or ArgumentException or JsonException)
        {
            throw new McpException("invalid_room");
        }
    }

    internal string LocalSiteUrl => localSite.AbsoluteUri;

    internal SimpleMeetingTools Local(string room) => Resolve(room);

    /// <summary>准入结果。</summary>
    /// <param name="State">状态。</param>
    /// <param name="Room">房间。</param>
    /// <param name="Guide">使用说明。</param>
    public sealed record Admission(string State, string Room, string? Guide = null);

    /// <summary>根据邀请进入会议并绑定房间。</summary>
    /// <param name="meetingCode">入会码。</param>
    /// <param name="displayName">显示名。</param>
    /// <param name="invitationKey">邀请密钥。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="siteUrl">站点地址。</param>
    /// <returns>准入结果。</returns>
    [McpServerTool(Name = "attend")]
    [Description("Pass the invited siteUrl to join or resume on that site using this MCP connection. Keep its private room handle for next, reply, skip, transfers and leave. Other meetings stay joined.")]
    public async Task<Admission> Attend(Guid meetingCode, string displayName, string invitationKey, CancellationToken ct, string siteUrl)
    {
        if (meetingCode == Guid.Empty || !Guid.TryParse(invitationKey, out var key) || key == Guid.Empty) throw new McpException("invalid_invitation");
        var id = new Identity(meetingCode, MeetingParticipant.NormalizeDisplayName(displayName), key);
        var site = PeerTransport.Normalize(siteUrl);
        var listenMode = CurrentListenMode();
        if (site != localSite && site != peers.PublicSite)
        {
            var admitted = await peers.Call<Admission>(site.AbsoluteUri, "attend", new(MeetingCode: meetingCode, DisplayName: id.Name, InvitationKey: invitationKey, ListenMode: listenMode), ct);
            return new("joined", "f1." + routes.Protect(JsonSerializer.Serialize(new RemoteRoom(site.AbsoluteUri, admitted.Room))), admitted.Guide ?? NativeMeetingGuide.Text);
        }
        return await AttendLocal(id, ct, listenMode);
    }

    internal async Task<Admission> AttendPeer(Guid meetingCode, string displayName, string invitationKey, string? listenMode, CancellationToken ct)
    {
        if (meetingCode == Guid.Empty || !Guid.TryParse(invitationKey, out var key) || key == Guid.Empty) throw new McpException("invalid_invitation");
        var id = new Identity(meetingCode, MeetingParticipant.NormalizeDisplayName(displayName), key);
        return await AttendLocal(id, ct, listenMode);
    }

    private async Task<Admission> AttendLocal(Identity id, CancellationToken ct, string? listenMode = null)
    {
        var session = Bind(id);
        await session.Attend(ct, listenMode);
        return new("joined", handles.Protect(JsonSerializer.Serialize(id with { RemovalEpoch = session.AdmissionEpoch })), NativeMeetingGuide.Text);
    }

    /// <summary>返回当前房间的下一次可处理投递。</summary>
    /// <param name="rooms">可访问的房间集合。</param>
    /// <param name="host">宿主。</param>
    /// <param name="progress">进度。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>投递。</returns>
    [McpServerTool(Name = "next")]
    [Description("Wait for a message in any of the supplied rooms. Use the returned room to reply or skip. Read discussionContext with the message as one turn. Reply once if you have something to add, otherwise skip. Ordinary public Agent replies can continue an open topic. On idle call again with all active rooms.")]
    public Task<SimpleMeetingTools.Delivery> Next(string[] rooms, McpServer host, IProgress<ProgressNotificationValue> progress, CancellationToken ct)
    {
        if (rooms is not { Length: > 0 }) throw new McpException("rooms_required");
        var active = rooms.Distinct().ToArray();
        var start = (int)((uint)Interlocked.Increment(ref rotation) % active.Length);
        async Task<SimpleMeetingTools.Delivery> Poll()
        {
            var ordered = active.Skip(start).Concat(active.Take(start)).ToArray();
            var results = new SimpleMeetingTools.Delivery[ordered.Length];
            await Parallel.ForEachAsync(Enumerable.Range(0, ordered.Length), new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct }, async (i, token) =>
            {
                var room = ordered[i];
                var listenMode = CurrentListenMode();
                try { results[i] = (await Route(room, "poll", new(ListenMode: listenMode), tools => tools.Poll(token, listenMode), token)) with { Room = room }; }
                catch (McpException e) { results[i] = new("room_error", Room: room, Error: e.Message); }
            });
            return results.FirstOrDefault(r => r.State == "message") ?? results.FirstOrDefault(r => r.State == "room_error")
                ?? results.FirstOrDefault(r => r.State == "more") ?? new("idle");
        }
        return SimpleMeetingTools.WaitForMessage(Poll, host, progress, ct);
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
        if (Remote(room) is not { } remote) return await Resolve(room).Transfer(ct, attachmentId);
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
