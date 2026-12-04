using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.UnitOfWork;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>将资料和讨论规则的变更登记给提交时在会的人类网页身份。</summary>
/// <param name="unitOfWork">业务变更所在的工作单元。</param>
public sealed class MeetingStatePublisher(IUnitOfWork unitOfWork)
    : IScopedDependency<IEventPublisher<MeetingInformationChanged>>, IEventPublisher<MeetingInformationChanged>
{
    /// <inheritdoc/>
    public void Publish(MeetingInformationChanged fact)
    {
        var source = Guid.NewGuid();
        Register(unitOfWork, fact.MeetingId, source, fact.MeetingId, "UpdateMeetingInfo", fact.Members);
        foreach (var member in fact.Members)
        {
            if (member.UserId is not Guid account || member.HiddenFromHistory && member.MembershipState == MeetingMembershipState.Left) continue;
            var id = MeetingDeliveryId.Create(fact.MeetingId, source, account, "UpdateMeetingInfo");
            unitOfWork.RegisterAdd(new AccountEventTarget(id) { MeetingId = fact.MeetingId, UserId = account,
                ParticipantId = member.ID, MembershipRevision = member.MembershipRevision, Type = "UpdateMeetingInfo" });
        }
    }

    internal static void Register(IUnitOfWork unitOfWork, Guid meetingId, Guid sourceId, Guid subjectId, string type, IReadOnlyList<MeetingParticipant> members)
    {
        foreach (var member in members)
        {
            if (member.MeetingId != meetingId || member.MembershipState != MeetingMembershipState.Joined || member.ParticipantType != ParticipantType.Human) continue;
            var eventId = MeetingDeliveryId.Create(meetingId, sourceId, member.ID, type);
            unitOfWork.RegisterAdd(WebEventTarget.Create(meetingId, sourceId, member.ID, member.MembershipRevision, type, subjectId, eventId));
        }
    }
}
