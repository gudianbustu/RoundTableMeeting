using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ModelContextProtocol;
using RoundTableMeeting.Authentication;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>供宿主插件按参会身份等待待处理消息通知。</summary>
[ApiController, AllowAnonymous, NoStoreResponse]
public sealed class AgentWakeController : ControllerBase
{
    internal const string Guide = "私下保存 room 和 wakeSite，按当前圆桌插件的来信唤醒指南继续。";

    /// <summary>发起一次收件检查，可选长等待。</summary>
    /// <param name="Room">入会时领取的私有句柄。</param>
    /// <param name="Wait">是否等待下一条消息，空闲最多等待 30 分钟。</param>
    public sealed record WakeRequest(string Room, bool Wait = false);

    /// <summary>使用签发 room 的入口检查收件箱，与 next 共用投递筛选与待确认消息。</summary>
    /// <param name="request">参会凭据及等待方式。</param>
    /// <param name="ct">监听器断开时取消等待。</param>
    /// <returns>待处理消息的标识或空闲状态。</returns>
    [HttpPost("/api/agent/wake")]
    public async Task<IActionResult> Poll(WakeRequest request, CancellationToken ct)
    {
        var tools = MultiMeetingTools.ForRequest(HttpContext);
        try
        {
            var delivery = await tools.ReadInbox(request.Room, request.Wait, ct, AgentActivityTracker.WakeupListenMode);
            return Ok(new { delivery.State, messageId = delivery.Message?.MessageId });
        }
        catch (Exception e) when (e is McpException or McpOperationException)
        {
            return e.Message is "invalid_room" or "meeting_left" or "membership_left" or "meeting_not_found"
                or "invitation_changed" or "participant_not_found" or "participant_removed"
                ? StatusCode(StatusCodes.Status410Gone)
                : StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
