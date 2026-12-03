namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>已经确认、归属于某场会议的业务事实。</summary>
/// <param name="MeetingId">事实所属会议。</param>
public abstract record MeetingEvent(Guid MeetingId);
