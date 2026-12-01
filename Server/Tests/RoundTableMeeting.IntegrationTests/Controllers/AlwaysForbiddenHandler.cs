using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RoundTableMeeting.IntegrationTests.Controllers;

/// <summary>
/// 保持授权要求未满足以测试拒绝访问
/// </summary>
public sealed class AlwaysForbiddenHandler : AuthorizationHandler<AlwaysForbiddenRequirement>
{
    /// <summary>
    /// 保持授权要求未满足
    /// </summary>
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, AlwaysForbiddenRequirement requirement) => Task.CompletedTask;
}
