using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.UnitOfWork;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>为可见房间目录的账号登记资料变更。</summary>
/// <param name="unitOfWork">业务变更所在的工作单元。</param>
public sealed class MeetingStatePublisher(IUnitOfWork unitOfWork)
    : IScopedDependency<IEventPublisher<MeetingInformationChanged>>, IEventPublisher<MeetingInformationChanged>
{
    /// <inheritdoc/>
    public void Publish(MeetingInformationChanged fact)
    {
        var source = Guid.NewGuid();
        foreach (var member in fact.Members)
        {
            if (member.UserId is not Guid account || member.HiddenFromHistory && member.MembershipState == MeetingMembershipState.Left) continue;
            var id = MeetingDeliveryId.Create(fact.MeetingId, source, account, "UpdateMeetingInfo");
            unitOfWork.RegisterAdd(new AccountEventTarget(id) { MeetingId = fact.MeetingId, UserId = account,
                ParticipantId = member.ID, MembershipRevision = member.MembershipRevision, Type = "UpdateMeetingInfo" });
        }
    }
}
