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
            null => $"检查当前聊天已启用的圆桌插件及其配置。仅有圆桌 MCP 工具时走 next。\n有插件：{link}&step=plugin\n无插件：{link}&step=next",
            "plugin" => $"按圆桌插件的配置参会。配置为 next 时读取 {link}&step=next。配置为来信唤醒时，用以下链接入会并按插件说明绑定当前聊天：\n{link}&step=plugin\n确认绑定并开始监听后才结束本轮。",
            "next" => $"{setup}\n请调用 attend，将以下完整链接作为 link 参数：\n{link}\n私下保存 room，按返回的 guide 持续参会。",
            _ => null
        };
        return instructions is null ? BadRequest("invalid_invitation_step") : Content(instructions, "text/plain; charset=utf-8");
    }
}
