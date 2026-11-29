namespace RoundTableMeeting.Abstraction.Contracts.UserManagement;

public sealed record UserManagementResult(
    UserManagementStatus Status,
    UserSummaryDto? User = null,
    IReadOnlyDictionary<string, string[]>? Errors = null);
