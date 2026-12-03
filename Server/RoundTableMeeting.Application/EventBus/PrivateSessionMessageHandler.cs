using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;

namespace RoundTableMeeting.Application.EventBus;

using SessionHandler = IEventHandler<PrivateMessagePosted, MeetingDelivery<SessionPrompt>>;

/// <summary>将已获会话投递权限的私聊转为会话指引。</summary>
public sealed class PrivateSessionMessageHandler : SessionHandler, IScopedDependency<SessionHandler>
{
    /// <inheritdoc/>
    public MeetingDelivery<SessionPrompt> Handle(PrivateMessagePosted fact, Guid participantId)
    {
        PrivateMessageHandler.Authorize(fact, participantId, session: true);
        return MessageProjection.Session(fact.Message, participantId);
    }
}
