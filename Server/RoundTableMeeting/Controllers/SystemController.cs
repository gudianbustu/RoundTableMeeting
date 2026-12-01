using Microsoft.AspNetCore.Mvc;
using RoundTableMeeting.Abstraction.Contracts;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Errors;
using Microsoft.AspNetCore.Authorization;

namespace RoundTableMeeting.Controllers;

/// <summary>
/// 提供系统运行状态查询端点
/// </summary>
/// <param name="systemStatusService">系统状态服务。</param>
[ApiController]
[Route("api/system")]
public sealed class SystemController(ISystemStatusService systemStatusService) : ControllerBase
{
    /// <summary>
    /// 返回服务、数据库和环境状态
    /// </summary>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含系统状态的 HTTP 响应。</returns>
    [AllowAnonymous]
    [HttpGet("status")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(SystemStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<ActionResult<SystemStatusDto>> GetStatusAsync(CancellationToken cancellationToken)
        => Ok(await systemStatusService.GetStatusAsync(cancellationToken));
}
