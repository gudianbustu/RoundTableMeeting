namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record MeetingChatSubscriptionAccessDto(Guid ParticipantId, long HighWatermarkSequence);
