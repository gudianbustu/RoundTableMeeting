using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Application.RealtimeChat;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>消息事务中已确定参与身份、提及对象和讨论模式的发言事实。</summary>
/// <param name="Message">本次保存的消息。</param>
/// <param name="Roster">同一事务读取的成员状态。</param>
/// <param name="Mentions">经过服务端识别的提及对象。</param>
/// <param name="Turn">发言所属的自由讨论轮次。</param>
public sealed record MessageRecorded(MeetingMessage Message, IReadOnlyList<MeetingParticipant> Roster,
    IReadOnlyList<ParsedMention> Mentions, MeetingDiscussionTurn? Turn) : MeetingEvent(Message.MeetingId);
