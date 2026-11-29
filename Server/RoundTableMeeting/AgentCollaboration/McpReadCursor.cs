using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

/// <summary>MCP读取游标。</summary>
/// <param name="AfterSequence">起始序号（不含）。</param>
/// <param name="ContentOffset">正文偏移量。</param>
public sealed record McpReadCursor(long AfterSequence, int ContentOffset = 0);
