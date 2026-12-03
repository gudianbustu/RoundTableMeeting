namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>已授权的网页出站引用，内部序号留在存储层。</summary>
/// <param name="EventId">原业务事务写入的事件标识。</param>
/// <param name="Type">网页处理器类型。</param>
/// <param name="SubjectId">可读取的消息或成员标识。</param>
public sealed record WebEventReference(Guid EventId, string Type, Guid SubjectId);
