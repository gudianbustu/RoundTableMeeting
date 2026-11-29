namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record ParticipantPresenceDto(Guid ParticipantId, string State, DateTimeOffset ChangedAt);
