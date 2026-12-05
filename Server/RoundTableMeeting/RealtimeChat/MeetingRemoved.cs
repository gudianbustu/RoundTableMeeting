using RoundTableMeeting.Abstraction.Contracts.EventBus;

namespace RoundTableMeeting.RealtimeChat;

/// <summary>会议物理删除后发给当前在线账号页面的刷新信号。</summary>
/// <param name="Id">已经删除的会议。</param>
/// <param name="Accounts">原成员中仍有可见入口的账号。</param>
public sealed record MeetingRemoved(Guid Id, IReadOnlySet<Guid> Accounts) : MeetingEvent(Id);
