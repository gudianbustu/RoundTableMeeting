namespace RoundTableMeeting.Abstraction.Contracts.Authentication;

/// <summary>
/// 标识一次凭据认证的结果
/// </summary>
public enum AuthenticateStatus {
    /// <summary>操作成功。</summary>
    Success,
    /// <summary>登录凭据不正确。</summary>
    InvalidCredentials,
    /// <summary>输入未通过校验。</summary>
    ValidationFailed }
