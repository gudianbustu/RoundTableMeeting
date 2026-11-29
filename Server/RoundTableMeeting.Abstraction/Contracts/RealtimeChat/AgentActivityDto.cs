namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record AgentActivityDto(Guid MeetingId, Guid ParticipantId, string State, Guid? ActiveTaskId, string? FailureCode, DateTimeOffset ChangedAt)
{
    public long Revision { get; init; }
    public string? Reason { get; init; }
    public bool? RetryExhausted { get; init; }
    public DateTimeOffset? NextRetryAt { get; init; }
    public string? ConnectionDisposition { get; init; }
}
