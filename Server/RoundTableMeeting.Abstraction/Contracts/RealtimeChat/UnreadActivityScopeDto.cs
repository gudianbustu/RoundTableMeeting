namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record UnreadActivityScopeDto(string Scope, Guid? PeerParticipantId, long Count, long LastSequence);
