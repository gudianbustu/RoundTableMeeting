namespace RoundTableMeeting.Abstraction.Contracts.Authentication;

/// <summary>
/// 携带当前用户查询状态及对应的用户信息
/// </summary>
public sealed record CurrentUserResult(CurrentUserStatus Status, CurrentUserDto? User = null);
