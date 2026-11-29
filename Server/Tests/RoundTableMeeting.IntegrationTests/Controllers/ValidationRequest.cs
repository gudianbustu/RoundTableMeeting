using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using System.ComponentModel.DataAnnotations;

namespace RoundTableMeeting.IntegrationTests.Controllers;

/// <summary>
/// 表示模型校验测试使用的请求体
/// </summary>
public sealed class ValidationRequest
{
    /// <summary>
    /// 获取模型校验测试使用的必填值
    /// </summary>
    [Required]
    public string? Name { get; init; }
}
