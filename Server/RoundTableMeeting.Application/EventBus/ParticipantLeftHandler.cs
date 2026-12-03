using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>为退出者关闭本场参与，为仍在线的观察者刷新成员。</summary>
public sealed class ParticipantLeftHandler : IEventHandler<ParticipantLeft, ParticipationDelivery>, IScopedDependency<IEventHandler<ParticipantLeft, ParticipationDelivery>>
{
    /// <inheritdoc/>
    public ParticipationDelivery Handle(ParticipantLeft fact, Guid participantId)
    {
        var type = participantId == fact.ParticipantId ? "CloseParticipation" : "UpdateParticipant";
        return new(MeetingDeliveryId.Create(fact.MeetingId, fact.FactId, participantId, type),
            fact.MeetingId, participantId, type, new(fact.ParticipantId));
    }
}
