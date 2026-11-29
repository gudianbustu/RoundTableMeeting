using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

/// <summary>MCP会议信息。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="Name">名称。</param>
/// <param name="Description">说明。</param>
/// <param name="Participants">参会者列表。</param>
public sealed record McpMeetingInfo(Guid MeetingId, string Name, string? Description, IReadOnlyList<McpParticipant> Participants);
