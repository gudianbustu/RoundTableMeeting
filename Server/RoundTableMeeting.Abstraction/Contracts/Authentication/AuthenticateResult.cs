namespace RoundTableMeeting.Abstraction.Contracts.Authentication;

/// <summary>
/// 携带认证状态、认证用户和字段校验错误
/// </summary>
/// <param name="Status">状态。</param>
/// <param name="User">用户。</param>
/// <param name="Errors">错误列表。</param>
public sealed record AuthenticateResult(AuthenticateStatus Status, CurrentUserDto? User = null, IReadOnlyDictionary<string, string[]>? Errors = null);
