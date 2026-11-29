using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public sealed record MessageEventConsumerDescriptor(string ConsumerName, Type ServiceType);
