using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>将消息读取入口的逐身份投影分派为对应的公屏或私聊事实。</summary>
public static class MessageEventBusExtensions
{
    /// <summary>为网页订阅派生追加消息的事件。</summary>
    /// <param name="bus">当前作用域的事件总线。</param>
    /// <param name="participantId">授权订阅的参会身份。</param>
    /// <param name="message">按该身份可见顺序映射的消息。</param>
    /// <returns>该身份的出站投递。</returns>
    public static MeetingDelivery<MessageDto> ProjectWebMessage(this IEventBus bus, Guid participantId, MessageDto message)
        => Project<MeetingDelivery<MessageDto>>(bus, participantId, message);

    /// <summary>为会话领取入口派生提示词投递。</summary>
    /// <param name="bus">当前作用域的事件总线。</param>
    /// <param name="participantId">授权订阅的参会身份。</param>
    /// <param name="message">按该身份可见顺序映射的消息。</param>
    /// <returns>该身份的出站投递。</returns>
    public static MeetingDelivery<SessionPrompt> ProjectSessionMessage(this IEventBus bus, Guid participantId, MessageDto message)
        => Project<MeetingDelivery<SessionPrompt>>(bus, participantId, message);

    private static TOutput Project<TOutput>(IEventBus bus, Guid participantId, MessageDto message) => message.Visibility switch
    {
        "public" => bus.Project<PublicMessagePosted, TOutput>(new(message), participantId),
        "private" => bus.Project<PrivateMessagePosted, TOutput>(new(message), participantId),
        _ => throw new InvalidOperationException("未知消息可见范围。")
    };
}
