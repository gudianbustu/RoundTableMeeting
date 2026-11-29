using System.ComponentModel.DataAnnotations;

namespace RoundTableMeeting.Abstraction.Contracts.Authentication;

/// <summary>调用方提交的变更密码请求参数。</summary>
public sealed class ChangePasswordRequest
{
    /// <summary>当前密码。</summary>
    [Required, StringLength(256)]
    public string? CurrentPassword { get; init; }
    /// <summary>新密码。</summary>
    [Required, StringLength(256)]
    public string? NewPassword { get; init; }
}
