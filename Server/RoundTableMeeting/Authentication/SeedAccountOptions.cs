using System.ComponentModel.DataAnnotations;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Authentication;

/// <summary>
/// 保存一个启动播种账号的配置
/// </summary>
public sealed class SeedAccountOptions
{
    /// <summary>
    /// 账号用户名
    /// </summary>
    [Required]
    public string? Username { get; set; }

    /// <summary>
    /// 账号昵称
    /// </summary>
    [Required]
    public string? Nickname { get; set; }

    /// <summary>
    /// 账号密码
    /// </summary>
    [Required]
    public string? Password { get; set; }
}
