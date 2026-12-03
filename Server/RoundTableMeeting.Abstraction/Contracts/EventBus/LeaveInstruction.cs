namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>退会指引及其稳定投递标识。</summary>
/// <param name="EventId">接收身份范围内的稳定投递标识。</param>
/// <param name="Type">输出事件类型。</param>
/// <param name="Purpose">会话的处理职责。</param>
/// <param name="Guide">服务端提供的可信操作指引。</param>
public sealed record LeaveInstruction(Guid EventId, string Type, string Purpose, string Guide);
