using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

public sealed record McpConnection(Guid ConnectionSessionId, Guid MeetingId, Guid ParticipantId, string DisplayName,
    long ConnectionGeneration, DateTimeOffset? LeaseExpiresAt, string? LifecycleProof);
