using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.RealtimeChat;
using ModelContextProtocol;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Authentication;
using RoundTableMeeting.Abstraction.Enums;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>处理会议成员的参会管理请求与插件确认。</summary>
[ApiController, NoStoreResponse]
public sealed class AgentControlController : ControllerBase
{
    /// <summary>插件报告已生效的模式并读取待执行请求。</summary>
    /// <param name="Room">插件入会取得的私有凭据。</param>
    /// <param name="Mode">本机实际使用的模式。</param>
    /// <param name="Acknowledged">已执行的网页请求标识。</param>
    public sealed record Report(string Room, string Mode, Guid? Acknowledged);

    /// <summary>根据有效参会凭据同步模式。</summary>
    /// <param name="report">当前模式与回执。</param>
    /// <param name="ct">请求取消令牌。</param>
    /// <returns>待插件处理的操作。</returns>
    [AllowAnonymous, HttpPost("/api/agent/plugin-control")]
    public async Task<IActionResult> Sync(Report report, CancellationToken ct)
    {
        if (report.Mode is not ("wake" or "next")) return BadRequest();
        try
        {
            return Ok(await MultiMeetingTools.ForRequest(HttpContext).Local(report.Room)
                .SyncPlugin(report.Mode, report.Acknowledged, ct));
        }
        catch (Exception e) when (e is McpException or McpOperationException)
        {
            return StatusCode(e.Message is "invalid_room" or "meeting_left" or "membership_left"
                or "meeting_not_found" or "participant_not_found" or "participant_removed" or "invitation_changed" ? 410 : 503);
        }
    }

    /// <summary>由在会的邀请人或创建者发起操作。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">受管理的 Agent。</param>
    /// <param name="action">期望的模式或退会操作。</param>
    /// <param name="ct">请求取消令牌。</param>
    /// <returns>请求是否已被接受。</returns>
    [Authorize, RequireBrowserOrigin, HttpPost("/api/meetings/{meetingId:guid}/participants/{participantId:guid}/control/{actionName}")]
    public async Task<IActionResult> RequestAction(Guid meetingId, Guid participantId, [FromRoute(Name="actionName")] string action, CancellationToken ct)
    {
        var result = await HttpContext.RequestServices.GetRequiredService<IMeetingWorkspaceService>()
            .RequestAgentActionAsync(meetingId, participantId, action, ct);
        if (result.Data is { } pending)
        {
            var presence = HttpContext.RequestServices.GetRequiredService<MeetingPresenceRegistry>();
            var connections = presence.GetConnections(meetingId, new HashSet<Guid> { pending.ReceiverId });
            if (connections.Count > 0)
                await HttpContext.RequestServices.GetRequiredService<IHubContext<MeetingChatHub>>()
                    .Clients.Clients(connections).SendAsync("meetingEvent", pending, ct);
        }
        return result.Status switch
        {
            MeetingOperationStatus.Accepted => result.Data is null ? Accepted() : Accepted(result.Data),
            MeetingOperationStatus.MeetingNotFound => NotFound(),
            MeetingOperationStatus.JoinConflict => Conflict(),
            MeetingOperationStatus.CreatorRequired => Forbid(),
            MeetingOperationStatus.Unauthenticated => Unauthorized(),
            _ => BadRequest()
        };
    }
}
