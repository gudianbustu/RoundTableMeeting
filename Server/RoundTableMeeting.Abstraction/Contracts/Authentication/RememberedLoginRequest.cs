using System.ComponentModel.DataAnnotations;

namespace RoundTableMeeting.Abstraction.Contracts.Authentication;

/// <summary>使用本浏览器保存的密码密文登录。</summary>
public sealed class RememberedLoginRequest
{
    /// <summary>保存的用户名。</summary>
    [Required, StringLength(128)]
    public required string Username { get; init; }

    /// <summary>密码密文。</summary>
    [Required, StringLength(4096)]
    public required string EncryptedPassword { get; init; }
}
