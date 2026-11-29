namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record MessageMentionDto(Guid ParticipantId, string DisplayName, int StartOffset, int Length)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsGroup { get; init; }
}
