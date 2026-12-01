namespace RoundTableMeeting.Abstraction.Contracts.Authentication;

/// <summary>账号设置结果。</summary>
/// <param name="Status">状态。</param>
/// <param name="User">用户。</param>
/// <param name="Errors">错误列表。</param>
public sealed record AccountSettingsResult(AccountSettingsStatus Status, CurrentUserDto? User = null,
    IReadOnlyDictionary<string, string[]>? Errors = null);
