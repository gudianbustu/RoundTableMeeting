namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

/// <summary>描述会议生命周期状态的数据。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="Status">状态。</param>
public sealed record MeetingLifecycleStatusDto(Guid MeetingId, string Status);
