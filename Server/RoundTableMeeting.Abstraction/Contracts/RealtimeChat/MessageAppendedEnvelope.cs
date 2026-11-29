namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record MessageAppendedEnvelope(Guid EventId, Guid MessageId, Guid MeetingId, long Sequence, DateTimeOffset OccurredAtUtc);
