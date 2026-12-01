using RoundTableMeeting.Abstraction.Contracts.UserManagement;

namespace RoundTableMeeting.Abstraction.Services;

/// <summary>
/// 定义内部测试阶段的最小用户管理用例。
/// </summary>
public interface IUserManagementService
{
    /// <summary>列出用户管理页面可见的账号。</summary>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>用户汇总列表。</returns>
    Task<IReadOnlyList<UserSummaryDto>> ListUsersAsync(CancellationToken cancellationToken = default);
    /// <summary>使用用户名和密码注册账号。</summary>
    /// <param name="username">用户名。</param>
    /// <param name="password">密码。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>注册状态及成功时的用户信息。</returns>
    Task<UserManagementResult> RegisterAsync(string username, string password, CancellationToken cancellationToken = default);
    /// <summary>创建用户账号。</summary>
    /// <param name="request">创建用户请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>用户管理结果。</returns>
    Task<UserManagementResult> CreateUserAsync(CreateUserRequest request, CancellationToken cancellationToken = default);
    /// <summary>修改指定用户的昵称。</summary>
    /// <param name="userId">用户标识。</param>
    /// <param name="request">更新昵称请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>用户管理结果。</returns>
    Task<UserManagementResult> UpdateNicknameAsync(Guid userId, UpdateNicknameRequest request, CancellationToken cancellationToken = default);
    /// <summary>修改账号的管理员权限。</summary>
    /// <param name="userId">用户标识。</param>
    /// <param name="request">更新管理员请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>用户管理结果。</returns>
    Task<UserManagementResult> UpdateAdminAsync(Guid userId, UpdateAdminRequest request, CancellationToken cancellationToken = default);
    /// <summary>为指定账号重置密码。</summary>
    /// <param name="userId">用户标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>用户管理结果。</returns>
    Task<UserManagementResult> ResetPasswordAsync(Guid userId, CancellationToken cancellationToken = default);
}
