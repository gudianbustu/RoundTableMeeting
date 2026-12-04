using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>某次在线或活动变化的候选受众与授权投影。</summary>
/// <param name="Meeting">当前会议。</param>
/// <param name="Subject">状态发生变化的成员。</param>
/// <param name="Roster">确认变化时的成员名单。</param>
public abstract record MemberStateChanged(Guid Meeting, Guid Subject, IReadOnlyList<MeetingParticipant> Roster) : MeetingEvent(Meeting);
