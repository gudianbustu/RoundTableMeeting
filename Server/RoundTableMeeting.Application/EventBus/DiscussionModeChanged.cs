using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>创建者切换模式时的生效边界和成员名单。</summary>
/// <param name="Change">事务中写入的模式变更记录。</param>
/// <param name="Members">变更时本场的成员。</param>
public sealed record DiscussionModeChanged(MeetingDiscussionChange Change, IReadOnlyList<MeetingParticipant> Members)
    : MeetingEvent(Change.MeetingId);
