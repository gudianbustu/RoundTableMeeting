namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>交给目标网页处理的成员事件。</summary>
/// <param name="EventId">接收身份范围内的稳定投递标识。</param>
/// <param name="MeetingId">会议标识。</param>
/// <param name="ReceiverId">有权接收本项投递的参会者。</param>
/// <param name="Type">输出事件类型。</param>
/// <param name="Payload">成员状态变化。</param>
public sealed record ParticipationDelivery(Guid EventId, Guid MeetingId, Guid ReceiverId, string Type, ParticipationChange Payload);
