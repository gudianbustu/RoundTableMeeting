using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>成员连接可达性已经改变。</summary>
/// <param name="Meeting">所属会议。</param>
/// <param name="Subject">发生变化的成员。</param>
/// <param name="Roster">确认变化时的参会名单。</param>
/// <param name="Presence">新的在线状态及时间。</param>
public sealed record ParticipantPresenceChanged(Guid Meeting, Guid Subject, IReadOnlyList<MeetingParticipant> Roster,
    ParticipantPresenceDto Presence) : MemberStateChanged(Meeting, Subject, Roster);
