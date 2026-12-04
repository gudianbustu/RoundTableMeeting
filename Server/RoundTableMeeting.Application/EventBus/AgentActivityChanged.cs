using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>Agent 的协议行为改变了可观察的活动状态。</summary>
/// <param name="Meeting">所属会议。</param>
/// <param name="Subject">发生变化的成员。</param>
/// <param name="Roster">确认变化时的参会名单。</param>
/// <param name="PublicActivity">可向第三人展示的投影。</param>
/// <param name="PrivateActivity">私聊当事人可见的投影。</param>
/// <param name="PrivateParticipants">可以接收私聊投影的身份。</param>
public sealed record AgentActivityChanged(Guid Meeting, Guid Subject, IReadOnlyList<MeetingParticipant> Roster,
    AgentActivityDto? PublicActivity, AgentActivityDto? PrivateActivity, IReadOnlySet<Guid>? PrivateParticipants)
    : MemberStateChanged(Meeting, Subject, Roster);
