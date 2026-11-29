using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RoundTableMeeting.Abstraction.Contracts.Authentication;
using RoundTableMeeting.Abstraction.Contracts.UserManagement;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Authentication;
using RoundTableMeeting.Errors;

namespace RoundTableMeeting.Controllers;

/// <summary>提供账号相关的 HTTP 接口。</summary>
/// <param name="settings">账号设置服务。</param>
[ApiController, Authorize, Route("api/account"), NoStoreResponse]
public sealed class AccountController(IAccountSettingsService settings) : ControllerBase
{
    /// <summary>修改指定用户的昵称。</summary>
    /// <param name="request">更新昵称请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含修改指定用户的昵称结果的 HTTP 响应。</returns>
    [HttpPatch("nickname"), RequireBrowserOrigin(true)]
    [ProducesResponseType(typeof(CurrentUserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status415UnsupportedMediaType, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> UpdateNickname(UpdateNicknameRequest request, CancellationToken cancellationToken)
        => ToResult(await settings.UpdateMyNicknameAsync(request, cancellationToken));

    /// <summary>更改账号密码。</summary>
    /// <param name="request">变更密码请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含更改账号密码结果的 HTTP 响应。</returns>
    [HttpPost("change-password"), RequireBrowserOrigin(true)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status415UnsupportedMediaType, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken)
        => ToResult(await settings.ChangeMyPasswordAsync(request, cancellationToken));

    private IActionResult ToResult(AccountSettingsResult result) => result.Status switch
    {
        AccountSettingsStatus.Success => result.User is null ? NoContent() : Ok(result.User),
        AccountSettingsStatus.Unauthenticated => ApiProblemDetailsWriter.CreateResult(HttpContext, 401, "unauthenticated"),
        AccountSettingsStatus.ValidationFailed => ApiProblemDetailsWriter.CreateResult(HttpContext, 400, "validation_failed", result.Errors),
        _ => ApiProblemDetailsWriter.CreateResult(HttpContext, 500, "internal_error")
    };
}
