using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

namespace RoundTableMeeting.Application.EventBus;

using WebHandler = IEventHandler<PublicMessagePosted, MeetingDelivery<MessageDto>>;

/// <summary>检查公屏消息的目标身份与讨论规则。</summary>
public sealed class PublicMessageHandler : WebHandler, IScopedDependency<WebHandler>
{
    /// <inheritdoc/>
    public MeetingDelivery<MessageDto> Handle(PublicMessagePosted fact, Guid participantId)
    {
        Authorize(fact, participantId, session: false);
        return MessageProjection.Web(fact.Message, participantId, "AppendPublicMessage");
    }

    internal static void Authorize(PublicMessagePosted evt, Guid participantId, bool session)
    {
        if (evt.Message.Visibility != "public" || participantId == Guid.Empty ||
            (session && !evt.Message.IsForAgent(participantId)))
            throw new InvalidOperationException("该身份不能接收这项公屏投递。");
    }
}
