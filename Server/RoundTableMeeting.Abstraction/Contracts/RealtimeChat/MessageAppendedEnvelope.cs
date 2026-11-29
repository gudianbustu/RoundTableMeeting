namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>消息已追加信封。</summary>
/// <param name="EventId">事件标识。</param>
/// <param name="MessageId">消息标识。</param>
/// <param name="MeetingId">会议标识。</param>
/// <param name="Sequence">序号。</param>
/// <param name="OccurredAtUtc">事件发生时间（UTC）。</param>
public sealed record MessageAppendedEnvelope(Guid EventId, Guid MessageId, Guid MeetingId, long Sequence, DateTimeOffset OccurredAtUtc);
