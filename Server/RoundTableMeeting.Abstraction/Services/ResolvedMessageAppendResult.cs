using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public sealed record ResolvedMessageAppendResult(
    Guid MessageId,
    Guid MeetingId,
    long Sequence,
    Guid? ParticipantId,
    string AuthorDisplayName,
    string Content,
    DateTimeOffset CreatedAtUtc) { public bool Replayed { get; init; } }
