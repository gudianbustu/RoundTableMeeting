namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

/// <summary>描述会议邀请的数据。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="MeetingCode">入会码。</param>
/// <param name="PublicSiteUrl">公开站点地址。</param>
public sealed record MeetingInvitationDto(Guid MeetingId, string MeetingCode, string? PublicSiteUrl = null);
