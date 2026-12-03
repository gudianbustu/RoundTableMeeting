namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>获准的退会请求。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="RequestId">持久化的请求标识。</param>
/// <param name="TargetParticipantId">被要求退会的参会者。</param>
/// <param name="RequestedBy">当前请求方身份；会话领取时无需载入。</param>
public sealed record LeaveRequested(Guid MeetingId, Guid RequestId, Guid TargetParticipantId, Guid? RequestedBy = null) : MeetingEvent(MeetingId);
