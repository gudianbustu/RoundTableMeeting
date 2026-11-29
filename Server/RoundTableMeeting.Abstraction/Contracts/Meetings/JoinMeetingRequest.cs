namespace RoundTableMeeting.Abstraction.Contracts.Meetings;
/// <summary>调用方提交的加入会议请求参数。</summary>
/// <param name="MeetingCode">入会码。</param>
/// <param name="DisplayName">显示名。</param>
public sealed record JoinMeetingRequest(string MeetingCode, string DisplayName);
