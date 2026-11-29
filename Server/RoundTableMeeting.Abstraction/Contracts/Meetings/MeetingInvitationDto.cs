namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

public sealed record MeetingInvitationDto(Guid MeetingId, string MeetingCode, string? PublicSiteUrl = null);
