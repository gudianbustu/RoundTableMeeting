using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>创建者提交有效的会议资料变更。</summary>
/// <param name="Meeting">已更新名称和说明的会议。</param>
/// <param name="Members">变更时本场的成员。</param>
public sealed record MeetingInformationChanged(Meeting Meeting, IReadOnlyList<MeetingParticipant> Members)
    : MeetingEvent(Meeting.ID);
