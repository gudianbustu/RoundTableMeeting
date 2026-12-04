using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>成员改名事务已确认的新显示名及本场名单。</summary>
/// <param name="Participant">已修改显示名的成员。</param>
/// <param name="Members">事务中的接收者范围。</param>
public sealed record ParticipantRenamed(MeetingParticipant Participant, IReadOnlyList<MeetingParticipant> Members)
    : MeetingEvent(Participant.MeetingId);
