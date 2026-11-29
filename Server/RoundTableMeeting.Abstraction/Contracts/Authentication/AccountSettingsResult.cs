namespace RoundTableMeeting.Abstraction.Contracts.Authentication;

public sealed record AccountSettingsResult(AccountSettingsStatus Status, CurrentUserDto? User = null,
    IReadOnlyDictionary<string, string[]>? Errors = null);
