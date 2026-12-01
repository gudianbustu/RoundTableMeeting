using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

/// <summary>MCP操作异常。</summary>
/// <param name="code">代码。</param>
public sealed class McpOperationException(string code) : Exception(code);
