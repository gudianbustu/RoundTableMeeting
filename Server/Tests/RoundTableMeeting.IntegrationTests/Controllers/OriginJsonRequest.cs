using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RoundTableMeeting.Authentication;

namespace RoundTableMeeting.IntegrationTests.Controllers;

/// <summary>
/// 表示来源保护端点使用的 JSON 请求体
/// </summary>
public sealed class OriginJsonRequest
{
    /// <summary>
    /// 获取来源保护端点使用的必填测试值
    /// </summary>
    [Required]
    public string? Name { get; init; }
}
