using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ModelContextProtocol;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>提供对端相关的 HTTP 接口。</summary>
[ApiController, AllowAnonymous, ApiExplorerSettings(IgnoreApi = true)]
public sealed class PeerController : ControllerBase
{
    /// <summary>接收并执行跨站会议命令。</summary>
    /// <param name="operation">需要执行的操作。</param>
    /// <param name="command">要处理的命令。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含接收并执行跨站会议命令结果的 HTTP 响应。</returns>
    [HttpPost("roundtable-peer/v1/{operation}")]
    public async Task<IActionResult> Command(string operation, [FromBody] PeerCommand command, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var local = MultiMeetingTools.ForRequest(HttpContext);
        var listenMode = command.ListenMode ?? Request.Headers[AgentActivityTracker.ListenModeHeaderName].FirstOrDefault();
        try
        {
            if (operation == "attend")
            {
                if (string.IsNullOrWhiteSpace(command.SignedInvitation) || command.AdmissionSession is not Guid sessionId || sessionId == Guid.Empty)
                    return BadRequest(new PeerTransport.PeerError("invalid_invitation"));
                return new JsonResult(await local.AttendSigned(command.SignedInvitation, sessionId, ct, listenMode), PeerJson.Options);
            }
            if (string.IsNullOrEmpty(command.Room)) return BadRequest(new PeerTransport.PeerError("invalid_room"));
            // Only a handle issued locally can be opened. This endpoint never forwards to a third site.
            var room = local.Local(command.Room);
            object value = operation switch
            {
                "room_chat_tools" => await room.Scene(Guid.Empty, null, default, ct, true),
                "room_chat_call" when command.SceneAction is { Name: not null } chat => await room.Scene(Guid.Empty, chat.Name, chat.Input, ct, true),
                "scene_tools" => await room.Scene(Guid.Empty, null, default, ct),
                "scene_call" when command.SceneAction is { Name: not null } action => await room.Scene(action.SceneGeneration, action.Name, action.Input, ct),
                "acknowledge_event" when command.EventId is Guid eventId => await room.CompleteDelivery(eventId, ct),
                "wait" => await room.WaitForMessage(listenMode, HttpContext.RequestServices.GetRequiredService<TimeProvider>(), ct, command.Preview, command.WaitAttempt),
                "poll" => await room.Poll(ct, listenMode, preview: command.Preview),
                "rename_self" when command.DisplayName is not null => await room.RenameSelf(command.DisplayName, ct),
                "list_participants" => await room.ListParticipants(ct),
                "leave" => await room.Leave(ct),
                _ => throw new McpException("invalid_peer_operation")
            };
            return new JsonResult(value, PeerJson.Options);
        }
        catch (Exception e) when (e is McpException or McpOperationException or BadHttpRequestException or ArgumentException)
        { return BadRequest(new PeerTransport.PeerError(e.Message)); }
    }

}
