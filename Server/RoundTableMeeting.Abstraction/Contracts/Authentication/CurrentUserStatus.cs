namespace RoundTableMeeting.Abstraction.Contracts.Authentication;

/// <summary>
/// 表示当前请求是否具有有效用户身份
/// </summary>
public enum CurrentUserStatus {
    /// <summary>操作成功。</summary>
    Success,
    /// <summary>当前请求未通过身份验证。</summary>
    Unauthenticated }
