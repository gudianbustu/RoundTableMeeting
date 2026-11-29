namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

public sealed record MeetingDeletionStatusDto(Guid MeetingId, Guid OperationId, string Status, string StatusUrl);
