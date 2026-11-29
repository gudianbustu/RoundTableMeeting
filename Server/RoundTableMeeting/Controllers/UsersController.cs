using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using RoundTableMeeting.Abstraction.Contracts.UserManagement;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Authentication;
using RoundTableMeeting.Errors;

namespace RoundTableMeeting.Controllers;

/// <summary>
/// 提供内部测试阶段的最小用户管理 API。
/// </summary>
/// <param name="userManagementService">用户管理服务。</param>
/// <param name="authentication">身份验证配置配置。</param>
[ApiController]
[Route("api/users")]
[Authorize(Policy = "AdminOnly")]
[NoStoreResponse]
public sealed class UsersController(IUserManagementService userManagementService, IOptions<AuthenticationOptions> authentication) : ControllerBase
{
    /// <summary>列出可访问的条目。</summary>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含用户汇总列表的 HTTP 响应。</returns>
    [HttpGet]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(IReadOnlyList<UserSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<UserSummaryDto>>> List(CancellationToken cancellationToken)
        => Ok(await userManagementService.ListUsersAsync(cancellationToken));

    /// <summary>创建记录。</summary>
    /// <param name="request">创建用户请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含创建记录结果的 HTTP 响应。</returns>
    [HttpPost]
    [RequireBrowserOrigin(true)]
    [ProducesResponseType(typeof(UserSummaryDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status415UnsupportedMediaType, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> Create(CreateUserRequest request, CancellationToken cancellationToken)
    {
        var password = authentication.Value.NewAccountInitialPassword;
        if (string.IsNullOrWhiteSpace(password) || password.Length > 256)
        {
            return ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status503ServiceUnavailable,
                "account_initial_password_configuration_invalid", new Dictionary<string, string[]>
                {
                    ["configuration"] = ["请为当前实例配置有效的 Authentication:NewAccountInitialPassword。"]
                });
        }

        var result = await userManagementService.CreateUserAsync(new CreateUserRequest
        {
            Username = request.Username,
            Nickname = request.Nickname,
            InitialPassword = password
        }, cancellationToken);
        return result.Status switch
        {
            UserManagementStatus.Success => StatusCode(StatusCodes.Status201Created, result.User),
            UserManagementStatus.UsernameConflict => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status409Conflict, "username_conflict"),
            UserManagementStatus.ValidationFailed => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status400BadRequest, "validation_failed", result.Errors),
            UserManagementStatus.Unauthenticated => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status401Unauthorized, "unauthenticated"),
            UserManagementStatus.Forbidden => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status403Forbidden, "forbidden"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status500InternalServerError, "internal_error")
        };
    }

    /// <summary>修改指定用户的昵称。</summary>
    /// <param name="userId">用户标识。</param>
    /// <param name="request">更新昵称请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含修改指定用户的昵称结果的 HTTP 响应。</returns>
    [HttpPatch("{userId:guid}/nickname")]
    [RequireBrowserOrigin(true)]
    [ProducesResponseType(typeof(UserSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status415UnsupportedMediaType, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> UpdateNickname(Guid userId, UpdateNicknameRequest request, CancellationToken cancellationToken)
    {
        var result = await userManagementService.UpdateNicknameAsync(userId, request, cancellationToken);
        return result.Status switch
        {
            UserManagementStatus.Success => Ok(result.User),
            UserManagementStatus.UserNotFound => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status404NotFound, "user_not_found"),
            UserManagementStatus.ValidationFailed => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status400BadRequest, "validation_failed", result.Errors),
            UserManagementStatus.Unauthenticated => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status401Unauthorized, "unauthenticated"),
            UserManagementStatus.Forbidden => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status403Forbidden, "forbidden"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status500InternalServerError, "internal_error")
        };
    }

    /// <summary>修改账号的管理员权限。</summary>
    /// <param name="userId">用户标识。</param>
    /// <param name="request">更新管理员请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含修改账号的管理员权限结果的 HTTP 响应。</returns>
    [HttpPatch("{userId:guid}/admin")]
    [RequireBrowserOrigin(true)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(UserSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status415UnsupportedMediaType, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> UpdateAdmin(Guid userId, UpdateAdminRequest request, CancellationToken cancellationToken)
    {
        var result = await userManagementService.UpdateAdminAsync(userId, request, cancellationToken);
        return result.Status switch
        {
            UserManagementStatus.Success => Ok(result.User),
            UserManagementStatus.LastAdminRequired => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status409Conflict, "last_admin_required"),
            UserManagementStatus.UserNotFound => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status404NotFound, "user_not_found"),
            UserManagementStatus.ValidationFailed => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status400BadRequest, "validation_failed", result.Errors),
            UserManagementStatus.Unauthenticated => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status401Unauthorized, "unauthenticated"),
            UserManagementStatus.Forbidden => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status403Forbidden, "forbidden"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status500InternalServerError, "internal_error")
        };
    }

    /// <summary>为指定账号重置密码。</summary>
    /// <param name="userId">用户标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含为指定账号重置密码结果的 HTTP 响应。</returns>
    [HttpPost("{userId:guid}/reset-password")]
    [RequireBrowserOrigin]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> ResetPassword(Guid userId, CancellationToken cancellationToken)
    {
        var result = await userManagementService.ResetPasswordAsync(userId, cancellationToken);
        return result.Status switch
        {
            UserManagementStatus.Success => NoContent(),
            UserManagementStatus.UserNotFound => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status404NotFound, "user_not_found"),
            UserManagementStatus.Unauthenticated => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status401Unauthorized, "unauthenticated"),
            UserManagementStatus.Forbidden => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status403Forbidden, "forbidden"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, StatusCodes.Status500InternalServerError, "internal_error")
        };
    }
}
