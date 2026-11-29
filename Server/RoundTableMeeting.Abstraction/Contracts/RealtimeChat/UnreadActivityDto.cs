namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record UnreadActivityDto(Guid ParticipantId, long ThroughSequence, IReadOnlyList<UnreadActivityScopeDto> Scopes);
