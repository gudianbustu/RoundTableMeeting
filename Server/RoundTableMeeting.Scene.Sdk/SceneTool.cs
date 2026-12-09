using System.Text.Json;

namespace RoundTableMeeting.Scene.Sdk;

/// <summary>扩展声明的 MCP 工具。</summary>
/// <param name="Name">工具名称。</param>
/// <param name="Description">工具说明。</param>
/// <param name="InputSchema">输入结构。</param>
public sealed record SceneTool(string Name, string Description, JsonElement InputSchema);
