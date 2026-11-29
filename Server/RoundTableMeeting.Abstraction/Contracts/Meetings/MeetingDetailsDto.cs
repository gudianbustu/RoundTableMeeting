namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

public sealed record MeetingDetailsDto(Guid MeetingId, string Name, string? Description, DateTimeOffset CreatedAt, ParticipantDto? CurrentParticipant, IReadOnlyList<ParticipantDto> Participants)
{
    public bool FreeDiscussion { get; init; }
    public string MembershipState { get; init; } = "joined";
    public required MeetingPermissionsDto Permissions { get; init; }
}
