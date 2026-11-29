namespace RoundTableMeeting.Abstraction.Contracts.UserManagement;

/// <summary>用户管理结果。</summary>
/// <param name="Status">状态。</param>
/// <param name="User">用户。</param>
/// <param name="Errors">错误列表。</param>
public sealed record UserManagementResult(
    UserManagementStatus Status,
    UserSummaryDto? User = null,
    IReadOnlyDictionary<string, string[]>? Errors = null);
