namespace RoundTableMeeting.Abstraction.Contracts.Authentication;

/// <summary>账号设置状态的取值。</summary>
public enum AccountSettingsStatus {
    /// <summary>操作成功。</summary>
    Success,
    /// <summary>当前请求未通过身份验证。</summary>
    Unauthenticated,
    /// <summary>输入未通过校验。</summary>
    ValidationFailed }
