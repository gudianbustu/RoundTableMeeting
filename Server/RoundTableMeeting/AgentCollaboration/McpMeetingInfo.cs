using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

public sealed record McpMeetingInfo(Guid MeetingId, string Name, string? Description, IReadOnlyList<McpParticipant> Participants);
