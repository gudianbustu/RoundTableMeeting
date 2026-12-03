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
        var template = step switch
        {
            null or "plugin" => "02-entry",
            "next" => "03-native",
            "script" => "04-script",
            _ => null
        };
        if (template is null) return BadRequest("invalid_invitation_step");

        using var stream = typeof(AgentInvitationPageController).Assembly
            .GetManifestResourceStream($"RoundTableMeeting.Prompts.{template}")
            ?? throw new InvalidOperationException($"Missing invitation template: {template}");
        using var reader = new StreamReader(stream);
        var instructions = reader.ReadToEnd()
            .Replace("<original signed invitation URL>", link)
            .Replace("<full guide URL>", link + "&step=next")
            .Replace("<full MCP participation guide URL>", link + "&step=next")
            .Replace("<full official script guide URL>", link + "&step=script")
            .Replace("<full RoundTable MCP URL>", site + "/mcp")
            .Replace("<full official script download URL>", site + "/agent/0.1.0/roundtable-mcp.mjs");
        return Content(instructions, "text/plain; charset=utf-8");
    }
}
