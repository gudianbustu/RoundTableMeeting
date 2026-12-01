using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

/// <summary>MCP消息列表。</summary>
/// <param name="Items">条目列表。</param>
/// <param name="NextCursor">下一次游标。</param>
/// <param name="VisibleThroughSequence">成员可见的最后序号。</param>
/// <param name="HasMore">是否还有下一页。</param>
/// <param name="Kind">类别。</param>
public sealed record McpMessages(IReadOnlyList<McpMessageFragment> Items, McpReadCursor NextCursor, long VisibleThroughSequence, bool HasMore, string Kind);
