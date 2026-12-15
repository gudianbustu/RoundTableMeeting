using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
using RoundTableMeeting.RoomChat.Abstraction.Contracts.RealtimeChat;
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
/// <param name="clock">用于限制收件等待时长的时钟。</param>
/// <param name="httpAccessor">HTTP 上下文访问器。</param>
public sealed class MultiMeetingTools(IServiceScopeFactory scopes, string directory, string? address, IDataProtectionProvider protection, PeerTransport peers, Uri localSite, TimeProvider clock, IHttpContextAccessor? httpAccessor = null)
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
            services.GetRequiredService<IDataProtectionProvider>(), services.GetRequiredService<PeerTransport>(), local,
            services.GetRequiredService<TimeProvider>(), services.GetService<IHttpContextAccessor>());
    }

    /// <summary>查询当前房间的场景操作与代次。</summary>
    /// <param name="room">入会取得的私有房间绑定。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>当前场景、代次和操作目录。</returns>
    [McpServerTool(Name = "scene_tools", ReadOnly = true)]
    [Description("List the current sceneId, sceneGeneration and operations (name, description, inputSchema) for this room.")]
    public Task<object> SceneTools(string room, CancellationToken ct)
        => Route(room, "scene_tools", new(), local => local.Scene(Guid.Empty, null, default, ct), ct);

    /// <summary>在指定代次执行当前扩展声明的操作。</summary>
    /// <param name="room">参会绑定。</param>
    /// <param name="sceneGeneration">scene_tools 返回的代次。</param>
    /// <param name="name">扩展操作名称。</param>
    /// <param name="input">业务参数对象。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>扩展执行结果。</returns>
    [McpServerTool(Name = "scene_call")]
    [Description("Run an operation listed by scene_tools. On scene_changed, query the room again.")]
    public async Task<object> SceneCall(string room, Guid sceneGeneration, string name, Dictionary<string, JsonElement> input, CancellationToken ct)
    {
        try
        {
            var arguments = JsonSerializer.SerializeToElement(input);
            return await Route(room, "scene_call", new() { SceneAction = new(sceneGeneration, name, arguments) },
                local => local.Scene(sceneGeneration, name, arguments, ct), ct);
        }
        catch (Exception e) when (e is BadHttpRequestException or ArgumentException or McpOperationException)
        {
            throw new McpException(e.Message);
        }
    }

    /// <summary>列出绑定房间的聊天操作。</summary>
    /// <param name="room">参会绑定。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>公屏、私聊、历史及附件工具。</returns>
    [McpServerTool(Name = "room_chat_tools", ReadOnly = true)]
    [Description("List room chat operations and their input schemas. Available across scene changes.")]
    public Task<object> RoomChatTools(string room, CancellationToken ct) =>
        Route(room, "room_chat_tools", new(), local => local.Scene(Guid.Empty, null, default, ct, true), ct);

    /// <summary>以当前成员身份执行房间聊天操作。</summary>
    /// <param name="room">参会绑定。</param>
    /// <param name="name">聊天操作名称。</param>
    /// <param name="input">聊天参数。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>聊天操作的结果。</returns>
    [McpServerTool(Name = "room_chat_call")]
    [Description("Run a room_chat_tools operation with the current room membership and active scene rules.")]
    public Task<object> RoomChatCall(string room, string name, Dictionary<string, JsonElement> input, CancellationToken ct)
    {
        var args = JsonSerializer.SerializeToElement(input);
        return RouteChat(room, name, args, ct);
    }

    private static readonly JsonSerializerOptions ChatArguments = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private Task<object> RouteChat(string room, string name, JsonElement args, CancellationToken ct) =>
        Route(room, "room_chat_call", new() { SceneAction = new(Guid.Empty, name, args) },
            local => local.Scene(Guid.Empty, name, args, ct, true), ct);

    /// <summary>向当前房间公屏发言。重试同一条消息时复用 clientSubmissionId。</summary>
    /// <param name="room">入会取得的房间绑定。</param>
    /// <param name="clientSubmissionId">本次发送的 UUID。重试同一条消息时复用。</param>
    /// <param name="content">消息正文。只发附件时传空字符串。</param>
    /// <param name="ct">取消令牌。</param>
    /// <param name="attachmentIds">已上传的附件标识。</param>
    /// <param name="candidates">选中的个人点名，位置和长度按 UTF-16 计算。</param>
    /// <param name="replyToMessageId">同一会话中的引用消息。</param>
    /// <returns>核心聊天操作结果。</returns>
    [McpServerTool(Name = "chat_send_public_message")]
    [Description("向当前房间公屏发言。重试同一条消息时复用 clientSubmissionId。")]
    public Task<object> SendPublicMessage(string room, Guid clientSubmissionId, string content, CancellationToken ct, Guid[]? attachmentIds = null, MentionCandidateDto[]? candidates = null, Guid? replyToMessageId = null) =>
        RouteChat(room, "chat_send_public_message", JsonSerializer.SerializeToElement(new { clientSubmissionId, content, attachmentIds, candidates, replyToMessageId }, ChatArguments), ct);

    /// <summary>向一名在会成员发私聊。通过成员 ID 或唯一房间昵称指定对方，重试时复用 clientSubmissionId。</summary>
    /// <param name="room">入会取得的房间绑定。</param>
    /// <param name="clientSubmissionId">本次发送的 UUID。重试同一条消息时复用。</param>
    /// <param name="content">消息正文。只发附件时传空字符串。</param>
    /// <param name="ct">取消令牌。</param>
    /// <param name="recipientParticipantId">私聊接收成员标识。</param>
    /// <param name="recipientDisplayName">私聊接收成员的房间昵称。</param>
    /// <param name="attachmentIds">已上传的附件标识。</param>
    /// <param name="candidates">选中的个人点名，位置和长度按 UTF-16 计算。</param>
    /// <param name="replyToMessageId">同一会话中的引用消息。</param>
    /// <returns>核心聊天操作结果。</returns>
    [McpServerTool(Name = "chat_send_private_message")]
    [Description("向一名在会成员发私聊。通过成员 ID 或唯一房间昵称指定对方，重试时复用 clientSubmissionId。")]
    public Task<object> SendPrivateMessage(string room, Guid clientSubmissionId, string content, CancellationToken ct, Guid? recipientParticipantId = null, string? recipientDisplayName = null, Guid[]? attachmentIds = null, MentionCandidateDto[]? candidates = null, Guid? replyToMessageId = null) =>
        RouteChat(room, "chat_send_private_message", JsonSerializer.SerializeToElement(new { clientSubmissionId, content, recipientParticipantId, recipientDisplayName, attachmentIds, candidates, replyToMessageId }, ChatArguments), ct);

    /// <summary>分页读取当前身份可见的公屏及私聊历史。用 nextBeforeSequence 向前翻页。</summary>
    /// <param name="room">入会取得的房间绑定。</param>
    /// <param name="ct">取消令牌。</param>
    /// <param name="messageId">可见消息的标识。</param>
    /// <param name="sequence">当前成员的可见消息位序，从 1 开始。</param>
    /// <param name="fromSequence">闭区间起点，和 toSequence 一起使用。</param>
    /// <param name="toSequence">闭区间终点。</param>
    /// <param name="beforeSequence">上一页返回的 nextBeforeSequence。</param>
    /// <param name="limit">每页消息数，默认 5，最多 10。</param>
    /// <returns>核心聊天操作结果。</returns>
    [McpServerTool(Name = "chat_history", ReadOnly = true)]
    [Description("按 messageId、个人可见位序 sequence 或闭区间 fromSequence 和 toSequence 查询，三者选一。默认最近 5 条，每页最多 10 条。续页保留范围并将 nextBeforeSequence 传入 beforeSequence。")]
    public Task<object> ChatHistory(string room, CancellationToken ct, long? beforeSequence = null, int? limit = null,
        Guid? messageId = null, long? sequence = null, long? fromSequence = null, long? toSequence = null) =>
        RouteChat(room, "chat_history", JsonSerializer.SerializeToElement(new { beforeSequence, limit, messageId, sequence, fromSequence, toSequence }, ChatArguments), ct);

    /// <summary>确认当前身份已处理指定事件。</summary>
    /// <param name="room">参会句柄。</param>
    /// <param name="eventId">事件标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>确认结果。</returns>
    [McpServerTool(Name = "acknowledge_event")]
    [Description("Acknowledge a notification after reading or an action from another scene after processing. Default meeting actions require a successful reply or optional skip. Retrying the same eventId is safe.")]
    public Task<bool> AcknowledgeEvent(string room, Guid eventId, CancellationToken ct)
        => Route(room, "acknowledge_event", new() { EventId = eventId }, local => local.CompleteDelivery(eventId, ct), ct);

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

    internal Task<SimpleMeetingTools.Delivery> ReadInbox(string room, bool wait, CancellationToken ct, string? listenMode = null, bool preview = false, int? waitAttempt = null)
    {
        var binding = ReadBinding(room);
        if (binding.Remote is { } remote)
            return peers.Call<SimpleMeetingTools.Delivery>(remote.Site, wait ? "wait" : "poll", new(Room: remote.Handle, ListenMode: listenMode) { Preview = preview, WaitAttempt = waitAttempt }, ct);
        var member = Bind(binding.Member!);
        return wait ? member.WaitForMessage(listenMode, clock, ct, preview, waitAttempt) : member.Poll(ct, listenMode, preview: preview);
    }

    internal Task<Admission> AttendSigned(string ticket, Guid sessionId, CancellationToken ct, string? listenMode = null)
    {
        using var scope = scopes.CreateScope();
        var invite = scope.ServiceProvider.GetRequiredService<AgentInvitationLinks>().Verify(ticket);
        return AttendLocal(new(invite.MeetingCode, invite.DisplayName, sessionId, AvatarUrl: invite.AvatarUrl, ParticipantId: invite.SeatId, RemovalEpoch: invite.SeatEpoch ?? 0, InviterUserId: invite.InviterUserId), ct, listenMode);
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
    [Description("Wait in one room. Start with waitAttempt=0 and normally copy nextWaitAttempt. After a lost response you can reuse the previous input. Keep attending after each task or topic. An available delivery returns immediately. An idle call waits up to 30 minutes.")]
    public async Task<SimpleMeetingTools.Delivery> Next(string room, int waitAttempt, CancellationToken ct)
    {
        SimpleMeetingTools.Delivery delivery;
        try
        {
            delivery = await ReadInbox(room, true, ct, CurrentListenMode(), waitAttempt: waitAttempt);
        }
        catch (McpException e) { delivery = new("room_error", Error: e.Message); }
        // DSH 和 ZCode 可能把参数相同的连续 next 调用判为重复循环。递增建议编号，让宿主下次调用时能改变参数。
        // 服务端允许重用旧编号，以便响应丢失后重试；消息确认独立于此编号。
        return delivery with { NextWaitAttempt = waitAttempt == int.MaxValue ? 0 : waitAttempt + 1 };
    }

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

    /// <summary>让当前参会者退出会议。</summary>
    /// <param name="room">房间。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>让当前参会者退出会议后返回的文本。</returns>
    [McpServerTool(Name = "leave")]
    [Description("On explicit request, leave only the specified room. Continue waiting in other rooms.")]
    public Task<string> Leave(string room, CancellationToken ct)
        => Route(room, "leave", new(), tool => tool.Leave(ct), ct);
}
