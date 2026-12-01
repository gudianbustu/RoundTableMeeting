using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RoundTableMeeting.Abstraction.Contracts.Meetings;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Authentication;
using RoundTableMeeting.Errors;
namespace RoundTableMeeting.Controllers;

/// <summary>提供Agent生命周期相关的 HTTP 接口。</summary>
/// <param name="service">会议生命周期服务。</param>
[ApiController]
[Route("api/agent/v1/lifecycle-status")]
[AllowAnonymous]
[NoStoreResponse]
public sealed class AgentLifecycleController(IMeetingLifecycleService service) : ControllerBase
{
    /// <summary>使用请求凭据查询会议生命周期状态。</summary>
    /// <param name="request">会议生命周期状态请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含使用请求凭据查询会议生命周期状态结果的 HTTP 响应。</returns>
    [HttpPost]
    [ProducesResponseType(typeof(MeetingLifecycleStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Status(MeetingLifecycleStatusRequest request, CancellationToken cancellationToken)
    {
        var result = await service.GetStatusAsync(request, cancellationToken);
        return result is null ? ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found") : Ok(result);
    }
}
