using Microsoft.AspNetCore.Authorization;
using RoundTableMeeting.Abstraction.Services;

namespace RoundTableMeeting.Authentication;

/// <summary>管理员授权处理器。</summary>
/// <param name="accessService">管理员访问权限服务。</param>
/// <param name="accessor">当前 HTTP 请求上下文访问器。</param>
public sealed class AdministratorAuthorizationHandler(IAdministratorAccessService accessService, IHttpContextAccessor accessor)
    : AuthorizationHandler<AdministratorRequirement>
{
    /// <inheritdoc/>
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AdministratorRequirement requirement)
    {
        if (await accessService.IsAdministratorAsync(accessor.HttpContext?.RequestAborted ?? CancellationToken.None))
            context.Succeed(requirement);
    }
}
