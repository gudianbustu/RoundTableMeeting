using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>消息事件消费者描述。</summary>
/// <param name="ConsumerName">消费者名称。</param>
/// <param name="ServiceType">服务类型。</param>
public sealed record MessageEventConsumerDescriptor(string ConsumerName, Type ServiceType);
