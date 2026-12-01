using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace RoundTableMeeting.Abstraction.Contracts.UserManagement;

/// <summary>调用方提交的更新管理员请求参数。</summary>
public sealed class UpdateAdminRequest
{
    /// <summary>是否为管理员。</summary>
    [Required, JsonRequired]
    public bool IsAdmin { get; init; }
}
