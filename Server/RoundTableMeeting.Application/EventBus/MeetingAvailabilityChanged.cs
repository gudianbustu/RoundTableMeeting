using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>删除开始和完成事务中的会议可用性事实。</summary>
/// <param name="Operation">同一删除操作的持久化回执。</param>
/// <param name="Members">清理前仍持有活动或历史入口的候选身份。</param>
public sealed record MeetingAvailabilityChanged(MeetingDeletionOperation Operation, IReadOnlyList<MeetingParticipant> Members)
    : MeetingEvent(Operation.MeetingId);
