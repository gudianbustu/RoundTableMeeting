using RoundTableMeeting.Abstraction.Contracts.Authentication;
using RoundTableMeeting.Abstraction.Contracts.UserManagement;

namespace RoundTableMeeting.Abstraction.Services;

/// <summary>维护当前登录账号的昵称和密码。</summary>
public interface IAccountSettingsService
{
    /// <summary>更新当前用户的账号昵称。</summary>
    /// <param name="request">更新昵称请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>账号设置结果。</returns>
    Task<AccountSettingsResult> UpdateMyNicknameAsync(UpdateNicknameRequest request, CancellationToken cancellationToken = default);
    /// <summary>验证当前用户的原密码并修改密码。</summary>
    /// <param name="request">变更密码请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>账号设置结果。</returns>
    Task<AccountSettingsResult> ChangeMyPasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken = default);
}
