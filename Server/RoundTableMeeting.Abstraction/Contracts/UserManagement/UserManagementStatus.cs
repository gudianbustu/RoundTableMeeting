namespace RoundTableMeeting.Abstraction.Contracts.UserManagement;

/// <summary>用户管理状态的取值。</summary>
public enum UserManagementStatus
{
    /// <summary>操作成功。</summary>
    Success,
    /// <summary>输入未通过校验。</summary>
    ValidationFailed,
    /// <summary>用户名已被其他账号使用。</summary>
    UsernameConflict,
    /// <summary>当前请求未通过身份验证。</summary>
    Unauthenticated,
    /// <summary>当前身份没有执行此操作的权限。</summary>
    Forbidden,
    /// <summary>必须保留至少一个管理员。</summary>
    LastAdminRequired,
    /// <summary>指定用户不存在。</summary>
    UserNotFound
}
