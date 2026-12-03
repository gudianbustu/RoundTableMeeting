using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>为入会时有权获取本场名单的人类成员派生更新通知。</summary>
public sealed class ParticipantJoinedHandler : IEventHandler<ParticipantJoined, ParticipationDelivery>, IScopedDependency<IEventHandler<ParticipantJoined, ParticipationDelivery>>
{
    /// <inheritdoc/>
    public ParticipationDelivery Handle(ParticipantJoined fact, Guid participantId)
    {
        const string type = "UpdateParticipant";
        return new(MeetingDeliveryId.Create(fact.MeetingId, fact.Fact.ID, participantId, type), fact.MeetingId, participantId, type, new(fact.Participant.ID));
    }
}
