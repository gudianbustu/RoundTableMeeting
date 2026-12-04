using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>为退出者关闭本场参与，为仍在线的观察者刷新成员。</summary>
public sealed class ParticipantLeftHandler : IEventHandler<ParticipantLeft, ParticipationDelivery>, IScopedDependency<IEventHandler<ParticipantLeft, ParticipationDelivery>>
{
    /// <inheritdoc/>
    public ParticipationDelivery Handle(ParticipantLeft fact, Guid participantId)
        => ForReceiver(fact.MeetingId, fact.FactId, fact.ParticipantId, participantId);

    internal static ParticipationDelivery ForReceiver(Guid meetingId, Guid factId, Guid subject, Guid participantId)
    {
        var type = participantId == subject ? "CloseParticipation" : "UpdateParticipant";
        return new(MeetingDeliveryId.Create(meetingId, factId, participantId, type),
            meetingId, participantId, type, new(subject));
    }
}
