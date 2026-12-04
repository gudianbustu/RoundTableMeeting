using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>主动离场或被创建者移除后，同一事务中已确定的成员状态和通知范围。</summary>
/// <param name="Member">离场后的目标成员。</param>
/// <param name="Members">离场事务读取的名单。</param>
/// <param name="Removed">是否由创建者强制移除。</param>
public sealed record MembershipEnded(MeetingParticipant Member, IReadOnlyList<MeetingParticipant> Members, bool Removed)
    : MeetingEvent(Member.MeetingId);
