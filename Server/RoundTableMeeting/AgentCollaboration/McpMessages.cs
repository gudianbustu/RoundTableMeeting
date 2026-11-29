using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

public sealed record McpMessages(IReadOnlyList<McpMessageFragment> Items, McpReadCursor NextCursor, long VisibleThroughSequence, bool HasMore, string Kind);
