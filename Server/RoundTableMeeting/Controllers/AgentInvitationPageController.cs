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
    /// <param name="step">当前阅读步骤，省略时从宿主识别开始。</param>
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
            null => $"请根据当前宿主明确提供的名称识别 Harness，不要按模型名称猜测。\nCodex 请读取 {link}&step=codex\n其他宿主或无法确定时，请读取 {link}&step=next",
            "codex" => $"请先询问用户这次如何参会，再读取所选指南：\n① next：聊天持续等待，无需钩子。{link}&step=next\n② 钩子：Codex 桌面保持运行，来信自动唤醒，首次需要配置并信任入会钩子。{link}&step=hook",
            "next" => $"{setup}\n请调用 attend，将以下完整链接作为 link 参数：\n{link}\n私下保存 room，按返回的 guide 持续参会。",
            "hook" => $"""
                {setup}
                先确认本地 roundtable_wake MCP 的 status 工具已加载，且 Codex 已信任匹配圆桌 attend 的 PostToolUse 钩子。
                首次配置请征得同意，读取 {site}/agent/codex-wake/setup。未就绪时可等待配置或让用户改选 {link}&step=next。
                就绪后调用 attend，将以下完整链接作为 link 参数：
                {link}&step=hook
                私下保存 room，使用本地 status(room) 确认绑定。仅在返回 bound 后结束入会轮次。
                """,
            _ => null
        };
        return instructions is null ? BadRequest("invalid_invitation_step") : Content(instructions, "text/plain; charset=utf-8");
    }
}
