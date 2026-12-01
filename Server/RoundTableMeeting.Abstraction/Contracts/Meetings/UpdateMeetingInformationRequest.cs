namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

/// <summary>调用方提交的更新会议信息请求参数。</summary>
/// <param name="Name">名称。</param>
/// <param name="Description">说明。</param>
public sealed record UpdateMeetingInformationRequest(string Name, string? Description);
