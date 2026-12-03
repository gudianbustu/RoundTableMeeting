using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>成员从非在会状态进入本场时发布；携带准入事务读取的受众快照。</summary>
/// <param name="Participant">本次创建或正式重入的成员。</param>
/// <param name="ExistingMembers">同一事务中已存储的成员，可能不包含新成员。</param>
public sealed record ParticipantJoined(MeetingParticipant Participant, IReadOnlyList<MeetingParticipant> ExistingMembers) : MeetingEvent(Participant.MeetingId)
{
    /// <summary>同一事实的唯一标识供各受众投递引用。</summary>
    public MeetingJoinFact Fact { get; } = MeetingJoinFact.Create(Participant);
}
