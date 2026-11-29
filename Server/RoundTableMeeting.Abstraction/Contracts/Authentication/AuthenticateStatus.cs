namespace RoundTableMeeting.Abstraction.Contracts.Authentication;

/// <summary>
/// 标识一次凭据认证的结果
/// </summary>
public enum AuthenticateStatus { Success, InvalidCredentials, ValidationFailed }
