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
    private string SiteUrl => HttpContext.RequestServices.GetRequiredService<MeetingSiteAddress>().PublicUrl?.TrimEnd('/')
            ?? $"{Request.Scheme}://{Request.Host}{Request.PathBase}";

    /// <summary>返回宿主原生 MCP 配置片段或通用接入说明。</summary>
    /// <param name="language">指南语言。</param>
    /// <param name="host">当前宿主的指南标识。</param>
    /// <returns>对应宿主配置的响应内容。</returns>
    [HttpGet("/agent/invite/config/{language}/{host}")]
    public IActionResult TimeoutGuide(string language, string host)
    {
        if (language is not ("en" or "zh")) return NotFound();
        var (resource, mediaType) = host switch
        {
            "codex" => ("RoundTableMeeting.Config.codex.toml", "application/toml"),
            "dsh" => ("RoundTableMeeting.Config.dsh.yaml", "application/yaml"),
            "zcode" or "antigravity" or "workbuddy" => ($"RoundTableMeeting.Config.{host}.json", "application/json"),
            "generic" => ($"RoundTableMeeting.Timeouts.{language}.generic", "text/plain"),
            _ => (null, null)
        };
        if (resource is null) return NotFound();
        using var stream = typeof(AgentInvitationPageController).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Missing MCP configuration: {resource}");
        using var reader = new StreamReader(stream);
        var url = SiteUrl + "/mcp";
        var template = reader.ReadToEnd();
        var body = host == "generic" ? template.Replace("<mcp-url>", url)
            : template.Replace("\"<mcp-url>\"", System.Text.Json.JsonSerializer.Serialize(url));
        return Content(body, mediaType + "; charset=utf-8");
    }

    /// <summary>读取签名邀请的 MCP 接入方式。</summary>
    /// <param name="t">完整签名载荷。</param>
    /// <param name="step">当前阅读步骤，省略时检查当前宿主的圆桌插件。</param>
    /// <param name="lang">指南语言，默认英文。</param>
    /// <returns>当前邀请的入会说明。</returns>
    [HttpGet("/agent/invite")]
    public IActionResult Read([FromQuery] string t, [FromQuery] string? step = null, [FromQuery] string lang = "en")
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Robots-Tag"] = "noindex";
        try { HttpContext.RequestServices.GetRequiredService<AgentInvitationLinks>().Verify(t); }
        catch (McpException error) when (error.Message == "temporary_invitation_expired")
        { return StatusCode(StatusCodes.Status410Gone, "短邀请已失效，请从会议页面重新生成临时邀请。"); }
        catch (McpException) { return BadRequest("invalid_invitation"); }
        var site = SiteUrl;
        var link = $"{site}/agent/invite?t={Uri.EscapeDataString(t)}";
        if (lang is not ("en" or "zh")) return BadRequest("invalid_guide_language");
        var guideLink = lang == "zh" ? link + "&lang=zh" : link;
        var template = step switch
        {
            null or "plugin" => "02-entry",
            "next" => "03-native",
            "script" => "04-script",
            _ => null
        };
        if (template is null) return BadRequest("invalid_invitation_step");

        using var stream = typeof(AgentInvitationPageController).Assembly
            .GetManifestResourceStream($"RoundTableMeeting.Prompts.{lang}.{template}")
            ?? throw new InvalidOperationException($"Missing invitation template: {template}");
        using var reader = new StreamReader(stream);
        var instructions = reader.ReadToEnd()
            .Replace("<官方脚本完整下载链接>", "<full official script download URL>")
            .Replace("<圆桌MCP完整地址>", "<full RoundTable MCP URL>")
            .Replace("<官方脚本参会指南完整链接>", "<full official script guide URL>")
            .Replace("<MCP参会指南完整链接>", "<full MCP participation guide URL>")
            .Replace("<原始签名邀请链接>", "<original signed invitation URL>")
            .Replace("<config base>", site + "/agent/invite/config/" + lang)
            .Replace("<original signed invitation URL>", link)
            .Replace("<full guide URL>", guideLink + "&step=next")
            .Replace("<full MCP participation guide URL>", guideLink + "&step=next")
            .Replace("<full official script guide URL>", guideLink + "&step=script")
            .Replace("<full RoundTable MCP URL>", site + "/mcp")
            .Replace("<full official script download URL>", site + "/agent/0.1.0/roundtable-mcp.mjs");
        return Content(instructions, "text/plain; charset=utf-8");
    }
}
