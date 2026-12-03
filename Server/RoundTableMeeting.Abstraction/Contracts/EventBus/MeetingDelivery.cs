namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>发送给一个身份的出站事件。</summary>
/// <param name="EventId">该目标的投递标识。</param>
/// <param name="MeetingId">事实所属会议。</param>
/// <param name="VisibleSequence">本身份可见流内的顺序。</param>
/// <param name="Type">端侧分派类型。</param>
/// <param name="Payload">授权投递内容。</param>
/// <typeparam name="T">当前业务对应的类型。</typeparam>
public sealed record MeetingDelivery<T>(Guid EventId, Guid MeetingId, long VisibleSequence, string Type, T Payload);
