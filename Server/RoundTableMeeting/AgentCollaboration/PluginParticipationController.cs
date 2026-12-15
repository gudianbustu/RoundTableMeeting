using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ModelContextProtocol;
using RoundTableMeeting.Authentication;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>插件通过本场私有绑定订阅会话事件，并分别确认宿主接收和业务处理。</summary>
[ApiController, AllowAnonymous, NoStoreResponse, Route("api/agent/plugin")]
public sealed class PluginParticipationController : ControllerBase
{
    /// <summary>邀请入会请求。</summary>
    /// <param name="Link">完整邀请链接。</param>
    /// <param name="AdmissionId">本次准入的稳定标识。</param>
    public sealed record JoinInput(string Link, Guid AdmissionId);
    /// <summary>房间订阅请求。</summary>
    /// <param name="Room">私有参会句柄。</param>
    public sealed record RoomInput(string Room);
    /// <summary>宿主投递请求。</summary>
    /// <param name="Room">私有参会句柄。</param>
    /// <param name="EventId">服务端派生事件标识。</param>
    public sealed record EventInput(string Room, Guid EventId);
    /// <summary>会议回复请求。</summary>
    /// <param name="Room">私有参会句柄。</param>
    /// <param name="MessageId">原消息标识。</param>
    /// <param name="Content">回复正文。</param>
    public sealed record ReplyInput(string Room, Guid MessageId, string Content);
    /// <summary>跳过待办请求。</summary>
    /// <param name="Room">私有参会句柄。</param>
    /// <param name="MessageId">原消息标识。</param>
    public sealed record SkipInput(string Room, Guid MessageId);

    /// <summary>调用当前参会绑定所列举的场景工具。</summary>
    /// <param name="Room">私有房间绑定。</param>
    /// <param name="SceneGeneration">列举时的场景代次。</param>
    /// <param name="Name">工具名称。</param>
    /// <param name="Input">业务参数。</param>
    public sealed record ToolInput(string Room,Guid SceneGeneration,string Name,JsonElement Input);

    /// <summary>修改当前参会身份的房间昵称。</summary>
    /// <param name="Room">私有参会句柄。</param>
    /// <param name="DisplayName">新的房间昵称。</param>
    public sealed record RenameSelfInput(string Room, string DisplayName);

    /// <summary>修改当前 Agent 在本房间的昵称。</summary>
    /// <param name="input">参会绑定与新昵称。</param>
    /// <param name="ct">请求取消信号。</param>
    /// <returns>改名结果。</returns>
    [HttpPost("rename-self")]
    public Task<IActionResult> RenameSelf(RenameSelfInput input, CancellationToken ct) => Execute(async () =>
        Ok(new { status = await Meetings.Local(input.Room).RenameSelf(input.DisplayName, ct) }));

    /// <summary>按参会绑定读取场景工具目录。</summary>
    /// <param name="input">房间绑定。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>当前工具与代次。</returns>
    [HttpPost("scene-tools")]
    public Task<IActionResult> SceneTools(RoomInput input,CancellationToken ct) => Execute(async () =>
        Ok(await Meetings.Local(input.Room).Scene(Guid.Empty,null,default,ct)));

    /// <summary>执行当前场景声明的工具。</summary>
    /// <param name="input">绑定、代次与工具参数。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>扩展业务结果。</returns>
    [HttpPost("scene-call")]
    public Task<IActionResult> SceneCall(ToolInput input,CancellationToken ct) => Execute(async () =>
        Ok(await Meetings.Local(input.Room).Scene(input.SceneGeneration,input.Name,input.Input,ct)));

    /// <summary>插件直接执行的房间聊天请求。</summary>
    /// <param name="Room">私有房间绑定。</param>
    /// <param name="Name">聊天操作名称。</param>
    /// <param name="Input">该操作的业务参数。</param>
    public sealed record ChatInput(string Room, string Name, JsonElement Input);

    /// <summary>以插件绑定的参会身份发送公屏、私聊或读取历史。</summary>
    /// <param name="input">绑定与聊天参数。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>核心聊天操作结果。</returns>
    [HttpPost("chat-call")]
    public Task<IActionResult> ChatCall(ChatInput input, CancellationToken ct) => Execute(async () =>
    {
        if (input.Name is not ("chat_send_public_message" or "chat_send_private_message" or "chat_history"))
            return BadRequest(new { error = "未知聊天操作。" });
        return Ok(await Meetings.Local(input.Room).Scene(Guid.Empty, input.Name, input.Input, ct, true));
    });

    private MultiMeetingTools Meetings => MultiMeetingTools.ForRequest(HttpContext);
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private async Task<IActionResult> Execute(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (BadHttpRequestException ex) { return StatusCode(ex.StatusCode,new { error=ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { error=ex.Message }); }
        catch (Exception ex) when (ex is McpException or McpOperationException)
        {
            var gone = ex.Message is "invalid_room" or "meeting_left" or "membership_left" or
                "meeting_not_found" or "invitation_changed" or "participant_removed" or "participant_not_found";
            return StatusCode(gone ? 410 : 409, new { error = ex.Message });
        }
    }

    /// <summary>验证邀请并准入。</summary>
    /// <param name="input">本次插件请求。</param>
    /// <param name="ct">请求取消信号。</param>
    /// <returns>该参会身份的操作结果。</returns>
    [HttpPost("join")]
    public Task<IActionResult> Join(JoinInput input, CancellationToken ct) => Execute(async () =>
    {
        if (input.AdmissionId == Guid.Empty) return BadRequest();
        var (site, ticket) = AgentInvitationLinks.Parse(input.Link);
        if (site != PeerTransport.Normalize($"{Request.Scheme}://{Request.Host}{Request.PathBase}/")) return BadRequest();
        var admission = await Meetings.AttendSigned(ticket, input.AdmissionId, ct, AgentActivityTracker.WakeupListenMode);
        return Ok(new { admission.Room, admission.ParticipantId });
    });

    /// <summary>持续推送当前身份的会话事件。</summary>
    /// <param name="input">本次插件请求。</param>
    /// <param name="ct">请求取消信号。</param>
    /// <returns>该参会身份的操作结果。</returns>
    [HttpPost("events")]
    public Task<IActionResult> Events(RoomInput input, CancellationToken ct) => Execute(async () =>
    {
        var member = Meetings.Local(input.Room);
        await member.SyncPlugin("wake", null, ct);
        using var watch = member.WatchInbox();
        var next = watch.Signal.Next;
        var item = await member.Poll(ct, AgentActivityTracker.WakeupListenMode, pluginStream: true, reconnect: true);
        Response.ContentType = "application/x-ndjson";
        Guid? sent = null;
        var heartbeat = DateTimeOffset.MinValue;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                if (item.EventId is Guid id && sent != id)
                {
                    await Response.WriteAsync(JsonSerializer.Serialize(item, Wire) + "\n", ct);
                    await Response.Body.FlushAsync(ct);
                    sent = id;
                }
                while (item.State != "more")
                {
                    var remaining = heartbeat - DateTimeOffset.UtcNow;
                    if (remaining <= TimeSpan.Zero)
                    {
                        var status = await member.SyncPlugin("wake", null, ct);
                        await Response.WriteAsync(JsonSerializer.Serialize(new { state = "mode", mode = status.Mode }, Wire) + "\n", ct);
                        await Response.Body.FlushAsync(ct);
                        heartbeat = DateTimeOffset.UtcNow.AddSeconds(20);
                        continue;
                    }
                    try { await next.WaitAsync(remaining, ct); break; }
                    catch (TimeoutException) { }
                }
                next = watch.Signal.Next;
                item = await member.Poll(ct, AgentActivityTracker.WakeupListenMode, pluginStream: true);
                if (item.State == "room_error") break;
            }
        }
        catch (Exception ex) when (Response.HasStarted && ex is McpException or McpOperationException)
        {
            // 结束流；重连时用新的 HTTP 状态向运行期报告资格失效。
        }
        return new EmptyResult();
    });

    /// <summary>由原聊天领取消息。模式变更立即结束等待，空闲连接发送保活。</summary>
    /// <param name="input">房间与切换请求标识。</param>
    /// <param name="ct">连接断开信号。</param>
    /// <returns>待办或模式变更。</returns>
    [HttpPost("next")]
    public Task<IActionResult> Next(EventInput input, CancellationToken ct) => Execute(async () =>
    {
        var member = Meetings.Local(input.Room);
        var once = string.Equals(Request.Query["once"], "true", StringComparison.OrdinalIgnoreCase);
        if (input.EventId != Guid.Empty && !once) await member.SyncPlugin("next", input.EventId, ct);
        Response.ContentType = "application/x-ndjson";
        using var watch = member.WatchInbox();
        var deadline = DateTimeOffset.UtcNow.AddMinutes(30);
        var heartbeat = DateTimeOffset.MinValue;
        while (true)
        {
            var next = watch.Signal.Next;
            var delivery = await member.Poll(ct, "next", pluginNext: true, preview: Request.Query["preview"] == "true");
            if (delivery.State == "more") continue;
            if (delivery.State != "idle" || once || DateTimeOffset.UtcNow >= deadline)
            {
                await Response.WriteAsync(JsonSerializer.Serialize(delivery, Wire) + "\n", ct);
                break;
            }
            if (DateTimeOffset.UtcNow >= heartbeat)
            {
                await Response.WriteAsync("\n", ct);
                await Response.Body.FlushAsync(ct);
                heartbeat = DateTimeOffset.UtcNow.AddSeconds(20);
            }
            while (!next.IsCompleted && DateTimeOffset.UtcNow < deadline)
            {
                var until = (heartbeat < deadline ? heartbeat : deadline) - DateTimeOffset.UtcNow;
                if (until > TimeSpan.Zero)
                    try { await next.WaitAsync(until, ct); break; } catch (TimeoutException) { }
                if (DateTimeOffset.UtcNow >= deadline) break;
                await member.RenewWait(ct);
                await Response.WriteAsync("\n", ct);
                await Response.Body.FlushAsync(ct);
                heartbeat = DateTimeOffset.UtcNow.AddSeconds(20);
            }
        }
        return new EmptyResult();
    });

    /// <summary>单次核对来信，不切换监听模式，也不领取行动。</summary>
    /// <param name="input">参会绑定。</param>
    /// <param name="ct">取消信号。</param>
    /// <returns>当前可领取事件或空闲状态。</returns>
    [HttpPost("check")]
    public Task<IActionResult> Check(RoomInput input, CancellationToken ct) => Execute(async () =>
        Ok(await Meetings.Local(input.Room).Poll(ct, AgentActivityTracker.WakeupListenMode, preview: true)));

    /// <summary>确认已读告知或按场景规则处理的事件。</summary>
    /// <param name="input">私有房间绑定和事件标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>持久化确认结果。</returns>
    [HttpPost("complete")]
    public Task<IActionResult> Complete(EventInput input, CancellationToken ct) => Execute(async () =>
        Ok(await Meetings.Local(input.Room).CompleteDelivery(input.EventId,ct)));

    /// <summary>登记宿主接受回执。</summary>
    /// <param name="input">本次插件请求。</param>
    /// <param name="ct">请求取消信号。</param>
    /// <returns>该参会身份的操作结果。</returns>
    [HttpPost("accepted")]
    public Task<IActionResult> Accepted(EventInput input, CancellationToken ct) => Execute(async () =>
        await Meetings.Local(input.Room).AcceptPluginDelivery(input.EventId, ct) ? NoContent() : Conflict());

    /// <summary>复核资格并读取事件。</summary>
    /// <param name="input">本次插件请求。</param>
    /// <param name="ct">请求取消信号。</param>
    /// <returns>该参会身份的操作结果。</returns>
    [HttpPost("read")]
    public Task<IActionResult> Read(EventInput input, CancellationToken ct) => Execute(async () =>
    {
        var delivery = await Meetings.Local(input.Room).Poll(ct, AgentActivityTracker.WakeupListenMode, requestedEvent: input.EventId);
        return Ok(delivery.State == "leave_requested" || delivery.EventId == input.EventId ? delivery : new SimpleMeetingTools.Delivery("stale"));
    });

    /// <summary>结束参会绑定。</summary>
    /// <param name="input">本次插件请求。</param>
    /// <param name="ct">请求取消信号。</param>
    /// <returns>该参会身份的操作结果。</returns>
    [HttpPost("leave")]
    public Task<IActionResult> Leave(RoomInput input, CancellationToken ct) => Execute(async () =>
        Ok(new { state = await Meetings.Leave(input.Room, ct) }));
}
