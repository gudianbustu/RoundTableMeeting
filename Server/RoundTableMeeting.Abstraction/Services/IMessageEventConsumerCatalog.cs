using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public interface IMessageEventConsumerCatalog
{
    IReadOnlyList<string> ConsumerNames { get; }
    Type GetRequiredServiceType(string consumerName);
}
