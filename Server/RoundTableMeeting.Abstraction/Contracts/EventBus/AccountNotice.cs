namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>账号通知载荷。私聊正文和其他收件人不进入该载荷。</summary>
/// <param name="EventId">同一账号各页面共用的投递标识。</param>
/// <param name="Type">网页动作。</param>
/// <param name="MeetingId">目标会议。</param>
/// <param name="MessageId">源消息。</param>
/// <param name="IsReplay">恢复或重试补投时为真。</param>
/// <param name="Availability">开始删除或删除完成时的终止状态。</param>
/// <param name="VisibleSequence">未读源消息在接收者授权视图中的序号。</param>
public sealed record AccountNotice(Guid EventId, string Type, Guid MeetingId, Guid? MessageId, bool IsReplay, string? Availability, long? VisibleSequence);
