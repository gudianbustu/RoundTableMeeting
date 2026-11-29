namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record MeetingDeletedDto(Guid MeetingId, DateTimeOffset DeletedAt, string ReasonCode = "meeting_deleted");
