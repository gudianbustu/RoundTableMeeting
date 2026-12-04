using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.UnitOfWork;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>为离场者原有的页面登记关闭指令，向仍在会的身份发布名单变更。</summary>
/// <param name="bus">按接收者派生离场动作的总线。</param>
/// <param name="unitOfWork">保存离场回执的工作单元。</param>
public sealed class MembershipEndedPublisher(IEventBus bus, IUnitOfWork unitOfWork)
    : IEventPublisher<MembershipEnded>, IScopedDependency<IEventPublisher<MembershipEnded>>
{
    /// <inheritdoc/>
    public void Publish(MembershipEnded fact)
    {
        var member = fact.Member;
        var factId = fact.Removed ? ParticipantRemoved.FactIdFor(fact.MeetingId, member.ID, member.MembershipRevision)
            : ParticipantLeft.FactIdFor(fact.MeetingId, member.ID, member.MembershipRevision);

        foreach (var receiver in fact.Members)
        {
            if (receiver.ParticipantType != ParticipantType.Human) continue;
            var closing = receiver.ID == member.ID;
            if (!closing && receiver.MembershipState != MeetingMembershipState.Joined) continue;
            var notice = fact.Removed
                ? bus.Project<ParticipantRemoved, ParticipationDelivery>(new(fact.MeetingId, factId, member.ID), receiver.ID)
                : bus.Project<ParticipantLeft, ParticipationDelivery>(new(fact.MeetingId, factId, member.ID), receiver.ID);
            var revision = closing ? member.MembershipRevision - 1 : receiver.MembershipRevision;
            unitOfWork.RegisterAdd(WebEventTarget.Create(fact.MeetingId, factId, receiver.ID, revision, notice.Type, member.ID, notice.EventId));
        }
    }
}
