using Microsoft.AspNetCore.Identity;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Application.AccountAccess;

/// <summary>
/// 表示密码哈希校验结果
/// </summary>
public enum AccountPasswordVerificationResult
{
    Invalid,
    Success
}
