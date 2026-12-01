namespace RoundTableMeeting.Abstraction.Contracts.Meetings;
/// <summary>调用方提交的预览加入请求参数。</summary>
/// <param name="MeetingCode">入会码。</param>
public sealed record PreviewJoinRequest(string MeetingCode);
