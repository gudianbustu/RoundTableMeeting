namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述会议已被删除的数据。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="DeletedAt">已删除时间。</param>
/// <param name="ReasonCode">原因代码。</param>
public sealed record MeetingDeletedDto(Guid MeetingId, DateTimeOffset DeletedAt, string ReasonCode = "meeting_deleted");
