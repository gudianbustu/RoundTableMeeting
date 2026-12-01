namespace RoundTableMeeting.Abstraction.Contracts.UserManagement;

/// <summary>
/// 提供给客户端的最小用户摘要。
/// </summary>
/// <param name="UserId">用户标识。</param>
/// <param name="Username">用户名。</param>
/// <param name="Nickname">昵称。</param>
/// <param name="IsAdmin">是否为管理员。</param>
public sealed record UserSummaryDto(Guid UserId, string Username, string Nickname, bool IsAdmin);
