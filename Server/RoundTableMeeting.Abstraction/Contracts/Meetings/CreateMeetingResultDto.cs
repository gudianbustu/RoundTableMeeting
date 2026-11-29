namespace RoundTableMeeting.Abstraction.Contracts.Meetings;
/// <summary>描述创建会议结果的数据。</summary>
/// <param name="Meeting">会议。</param>
/// <param name="Invitation">邀请。</param>
public sealed record CreateMeetingResultDto(MeetingDetailsDto Meeting, MeetingInvitationDto Invitation);
