using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

namespace RoundTableMeeting.Application.EventBus;

using WebHandler = IEventHandler<PrivateMessagePosted, MeetingDelivery<MessageDto>>;

/// <summary>将已保存的私聊限定在原发送者和收件人之间，只允许收件会话领取指引。</summary>
public sealed class PrivateMessageHandler : WebHandler, IScopedDependency<WebHandler>
{
    /// <inheritdoc/>
    public MeetingDelivery<MessageDto> Handle(PrivateMessagePosted fact, Guid participantId)
    {
        Authorize(fact, participantId, session: false);
        return MessageProjection.Web(fact.Message, participantId, "AppendPrivateMessage");
    }

    internal static void Authorize(PrivateMessagePosted evt, Guid participantId, bool session)
    {
        var message = evt.Message;
        if (message.Visibility != "private" || message.Author.Kind == MessageAuthorKind.System
            || message.Author.ParticipantId is not Guid sender || sender == Guid.Empty
            || message.Recipient?.ParticipantId is not Guid recipient || recipient == Guid.Empty
            || sender == recipient)
            throw new InvalidOperationException("无权投递此事件。");

        if (participantId != recipient && (session || participantId != sender))
            throw new InvalidOperationException("无权投递此事件。");
    }
}
