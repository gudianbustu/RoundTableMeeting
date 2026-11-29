namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record MentionCandidateDto(Guid ParticipantId, int StartOffset, int Length);
