using Microsoft.AspNetCore.Identity;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Application.AccountAccess;

/// <summary>
/// 表示密码哈希校验结果
/// </summary>
public enum AccountPasswordVerificationResult
{
    /// <summary>输入或当前状态无效。</summary>
    Invalid,
    /// <summary>操作成功。</summary>
    Success
}
