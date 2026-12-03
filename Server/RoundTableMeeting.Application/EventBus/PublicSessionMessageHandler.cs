using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;

namespace RoundTableMeeting.Application.EventBus;

using SessionHandler = IEventHandler<PublicMessagePosted, MeetingDelivery<SessionPrompt>>;

/// <summary>将已获会话投递权限的公屏消息转为会话指引。</summary>
public sealed class PublicSessionMessageHandler : SessionHandler, IScopedDependency<SessionHandler>
{
    /// <inheritdoc/>
    public MeetingDelivery<SessionPrompt> Handle(PublicMessagePosted fact, Guid participantId)
    {
        PublicMessageHandler.Authorize(fact, participantId, session: true);
        return MessageProjection.Session(fact.Message, participantId);
    }
}
