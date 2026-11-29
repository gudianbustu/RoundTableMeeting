namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record MessageAuthorDto(Guid? ParticipantId, MessageAuthorKind Kind, string DisplayName)
{
    public string? AvatarUrl { get; init; }
    public int? AvatarColorSlot { get; init; }
}
