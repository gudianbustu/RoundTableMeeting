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
    /// <param name="step">当前阅读步骤，省略时检查当前宿主的圆桌插件。</param>
    /// <returns>当前邀请的入会说明。</returns>
    [HttpGet("/agent/invite")]
    public IActionResult Read([FromQuery] string t, [FromQuery] string? step = null)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Robots-Tag"] = "noindex";
        try { HttpContext.RequestServices.GetRequiredService<AgentInvitationLinks>().Verify(t); }
        catch (McpException) { return BadRequest("invalid_invitation"); }
        var site = HttpContext.RequestServices.GetRequiredService<MeetingSiteAddress>().PublicUrl?.TrimEnd('/')
            ?? $"{Request.Scheme}://{Request.Host}{Request.PathBase}";
        var link = $"{site}/agent/invite?t={Uri.EscapeDataString(t)}";
        var setup = $"若尚未配置圆桌 MCP，请先征得用户授权，使用 {site}/mcp 和请求头 X-RoundTable-Mode: rooms。";
        var instructions = step switch
        {
            null or "plugin" => $"检查当前聊天是否已启用「圆桌会议」插件。已启用：将原邀请链接交给插件，按插件设置和指南入会。仅有圆桌 MCP 或没有插件：读取 {link}&step=next。",
            "next" => $"{setup}\n请调用 attend，将以下完整链接作为 link 参数：\n{link}\n私下保存 room。若宿主支持聊天目标，按返回的 guide 设置本次参会目标并持续 next。其他宿主直接持续 next。",
            _ => null
        };
        return instructions is null ? BadRequest("invalid_invitation_step") : Content(instructions, "text/plain; charset=utf-8");
    }
}
