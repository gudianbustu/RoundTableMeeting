namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record MeetingChatSubscriptionDto(IReadOnlyList<Guid> OnlineParticipantIds, long HighWatermarkSequence, IReadOnlyList<AgentActivityDto> AgentActivities);
