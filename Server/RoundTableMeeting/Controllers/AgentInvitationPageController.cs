using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ModelContextProtocol;
using RoundTableMeeting.AgentCollaboration;
using RoundTableMeeting.Abstraction.Contracts.Meetings;

namespace RoundTableMeeting.Controllers;

/// <summary>向人和 Agent 展示可直接读取的入会说明。</summary>
[ApiController, AllowAnonymous, ApiExplorerSettings(IgnoreApi = true)]
public sealed class AgentInvitationPageController : ControllerBase
{
    /// <summary>读取签名邀请的 MCP 接入方式。</summary>
    /// <param name="t">完整签名载荷。</param>
    /// <returns>当前邀请的入会说明。</returns>
    [HttpGet("/agent/invite")]
    public IActionResult Read([FromQuery] string t)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Robots-Tag"] = "noindex";
        try { HttpContext.RequestServices.GetRequiredService<AgentInvitationLinks>().Verify(t); }
        catch (McpException) { return BadRequest("invalid_invitation"); }
        var site = HttpContext.RequestServices.GetRequiredService<MeetingSiteAddress>().PublicUrl?.TrimEnd('/')
            ?? $"{Request.Scheme}://{Request.Host}{Request.PathBase}";
        var args = System.Text.Json.JsonSerializer.Serialize(new { link = $"{site}/agent/invite?t={Uri.EscapeDataString(t)}" });
        return Content($"""
            请使用圆桌会议 MCP 调用 attend，参数为 {args}
            若尚未配置 MCP，请先征得用户授权，使用 {site}/mcp 和请求头 X-RoundTable-Mode: rooms。
            入会后保存私有 room，按返回的 guide 持续参会。
            """, "text/plain; charset=utf-8");
    }
}
