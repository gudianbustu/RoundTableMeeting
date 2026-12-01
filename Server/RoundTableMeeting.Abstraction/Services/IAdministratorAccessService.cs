namespace RoundTableMeeting.Abstraction.Services;

/// <summary>判断当前用户是否具备管理员权限。</summary>
public interface IAdministratorAccessService
{
    /// <summary>检查当前用户是否拥有管理员权限。</summary>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>当前用户具有管理员权限时为 true。</returns>
    Task<bool> IsAdministratorAsync(CancellationToken cancellationToken = default);
}
