namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>MCP接收者选择条件。</summary>
/// <param name="RequestedName">请求使用的显示名。</param>
/// <param name="CurrentlyResolvedId">当前已解析出的参会者标识。</param>
public sealed record McpRecipientSelector(string? RequestedName, Guid? CurrentlyResolvedId);
