using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public interface IMessageEventConsumer
{
    Task ConsumeAsync(MessageAppendedEnvelope envelope, CancellationToken cancellationToken = default);
}
