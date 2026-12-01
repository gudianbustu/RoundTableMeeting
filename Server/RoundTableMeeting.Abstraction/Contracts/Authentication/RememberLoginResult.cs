namespace RoundTableMeeting.Abstraction.Contracts.Authentication;

/// <summary>返回本次登录用户和供下次登录使用的限时密码密文。</summary>
/// <param name="User">当前用户。</param>
/// <param name="EncryptedPassword">密码密文。</param>
public sealed record RememberLoginResult(CurrentUserDto User, string EncryptedPassword);
