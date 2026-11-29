namespace RoundTableMeeting.Abstraction.Contracts.Authentication;

/// <summary>
/// 表示提供给客户端的当前用户信息
/// </summary>
/// <param name="UserId">用户标识。</param>
/// <param name="Username">用户名。</param>
/// <param name="Nickname">昵称。</param>
/// <param name="IsAdmin">是否为管理员。</param>
public sealed record CurrentUserDto(Guid UserId, string Username, string Nickname, bool IsAdmin)
{
    /// <summary>头像地址。</summary>
    public string? AvatarUrl { get; init; }
}
