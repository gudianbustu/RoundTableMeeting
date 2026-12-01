using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>处理已提交的会议消息追加事件。</summary>
public interface IMessageEventConsumer
{
    /// <summary>处理一次消息已追加事件。</summary>
    /// <param name="envelope">信封。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    Task ConsumeAsync(MessageAppendedEnvelope envelope, CancellationToken cancellationToken = default);
}
