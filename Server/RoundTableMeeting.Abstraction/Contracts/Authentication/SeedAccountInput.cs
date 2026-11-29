namespace RoundTableMeeting.Abstraction.Contracts.Authentication;

/// <summary>
/// 表示应用启动后必须存在的种子账号
/// </summary>
/// <param name="Username">用户名。</param>
/// <param name="Nickname">昵称。</param>
/// <param name="Password">密码。</param>
public sealed record SeedAccountInput(string Username, string Nickname, string Password);
