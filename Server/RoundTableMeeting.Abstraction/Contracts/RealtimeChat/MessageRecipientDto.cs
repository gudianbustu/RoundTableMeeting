namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record MessageRecipientDto(Guid ParticipantId, string DisplayName);
