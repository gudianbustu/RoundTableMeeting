namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>经宿主会话验证的会议身份，离场代次防止重入后误领先前的待办。</summary>
/// <param name="MeetingId">当前会议。</param>
/// <param name="ParticipantId">当前会话所属的参会者。</param>
/// <param name="RemovalEpoch">该身份最近一次离场后的代次。</param>
public sealed record SessionEventBinding(Guid MeetingId, Guid ParticipantId, long RemovalEpoch);
