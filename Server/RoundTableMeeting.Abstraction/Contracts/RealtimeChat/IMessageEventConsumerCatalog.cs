using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>将持久化的消费者名称解析为依赖注入容器中的服务类型。</summary>
public interface IMessageEventConsumerCatalog
{
    /// <summary>消费者名称列表。</summary>
    IReadOnlyList<string> ConsumerNames { get; }
    /// <summary>按消费者名称取得应从依赖注入容器解析的服务类型。</summary>
    /// <param name="consumerName">消费者名称。</param>
    /// <returns>能够处理该名称对应事件的服务类型。</returns>
    Type GetRequiredServiceType(string consumerName);
}
