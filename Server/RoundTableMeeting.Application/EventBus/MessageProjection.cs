using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>为已授权的收件者生成稳定的消息投递标识、可见顺序和载荷。</summary>
internal static class MessageProjection
{
    internal static MeetingDelivery<MessageDto> Web(MessageDto message, Guid participantId, string type)
        => Create(message, participantId, type, message);

    internal static MeetingDelivery<SessionPrompt> Session(MessageDto message, Guid participantId)
    {
        var prompt = message.OptionalAgentResponse && message.Visibility == "public"
            ? new SessionPrompt("OptionalResponse", "根据讨论内容决定是否接话，使用当前消息标识调用 reply 或 skip。", message)
            : new SessionPrompt("ActionRequired", "处理收到的会议消息，使用当前消息标识调用 reply 或 skip。", message);
        return Create(message, participantId, "SessionPromptDelivery", prompt);
    }

    private static MeetingDelivery<T> Create<T>(MessageDto message, Guid participantId, string type, T payload)
        => new(MeetingDeliveryId.Create(message.MeetingId, message.MessageId, participantId, type),
            message.MeetingId, message.Sequence, type, payload);
}
