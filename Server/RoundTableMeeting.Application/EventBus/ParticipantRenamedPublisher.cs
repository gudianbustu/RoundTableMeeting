using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.UnitOfWork;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>登记本场人类网页的名单刷新指令。</summary>
/// <param name="unitOfWork">与改名操作共用的工作单元。</param>
public sealed class ParticipantRenamedPublisher(IUnitOfWork unitOfWork)
    : IEventPublisher<ParticipantRenamed>, IScopedDependency<IEventPublisher<ParticipantRenamed>>
{
    /// <inheritdoc/>
    public void Publish(ParticipantRenamed fact)
    {
        var sourceId = Guid.NewGuid();
        foreach (var member in fact.Members)
        {
            if (member.ParticipantType != ParticipantType.Human || member.MembershipState != MeetingMembershipState.Joined) continue;
            const string type = "UpdateParticipant";
            var eventId = MeetingDeliveryId.Create(fact.MeetingId, sourceId, member.ID, type);
            unitOfWork.RegisterAdd(WebEventTarget.Create(fact.MeetingId, sourceId, member.ID, member.MembershipRevision,
                type, fact.Participant.ID, eventId));
        }
    }
}
