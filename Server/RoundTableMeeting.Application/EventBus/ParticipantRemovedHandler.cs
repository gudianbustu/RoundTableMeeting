using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>成员被移除后，对原页面和其他在会成员分别生成终止与刷新指令。</summary>
public sealed class ParticipantRemovedHandler : IEventHandler<ParticipantRemoved, ParticipationDelivery>, IScopedDependency<IEventHandler<ParticipantRemoved, ParticipationDelivery>>
{
    /// <inheritdoc/>
    public ParticipationDelivery Handle(ParticipantRemoved fact, Guid participantId)
        => ParticipantLeftHandler.ForReceiver(fact.MeetingId, fact.FactId, fact.ParticipantId, participantId);
}
