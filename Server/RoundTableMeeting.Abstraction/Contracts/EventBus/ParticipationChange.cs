namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>成员状态更新的目标。</summary>
/// <param name="ParticipantId">发生变化的参会者。</param>
public sealed record ParticipationChange(Guid ParticipantId);
