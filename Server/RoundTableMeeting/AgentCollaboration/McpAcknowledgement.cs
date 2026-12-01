using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

/// <summary>MCP确认回执。</summary>
/// <param name="State">状态。</param>
public sealed record McpAcknowledgement(string State);
