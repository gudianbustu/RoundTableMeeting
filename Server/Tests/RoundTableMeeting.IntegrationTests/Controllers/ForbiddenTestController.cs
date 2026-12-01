using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RoundTableMeeting.IntegrationTests.Controllers;

/// <summary>
/// 提供拒绝访问响应测试端点
/// </summary>
[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
[Route("__test/forbidden")]
[Authorize(Policy = "AlwaysForbidden")]
public sealed class ForbiddenTestController : ControllerBase
{
    /// <summary>
    /// 返回测试端点所需的响应
    /// </summary>
    [HttpGet]
    public IActionResult Get() => Ok(new { reached = true });
}
