namespace RoundTableMeeting.Abstraction.Contracts.Meetings;
/// <summary>描述加入预览的数据。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="MeetingName">会议名称。</param>
/// <param name="Description">说明。</param>
/// <param name="DefaultDisplayName">默认显示名。</param>
/// <param name="AlreadyJoined">是否已经加入会议。</param>
/// <param name="ExistingDisplayName">已存在的显示名。</param>
public sealed record JoinPreviewDto(Guid MeetingId, string MeetingName, string? Description, string DefaultDisplayName, bool AlreadyJoined, string? ExistingDisplayName);
