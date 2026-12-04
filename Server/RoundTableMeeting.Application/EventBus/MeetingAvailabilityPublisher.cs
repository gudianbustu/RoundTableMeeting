using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.UnitOfWork;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>删除业务数据前固定接收账号，清理后仍能按页恢复终止结果。</summary>
/// <param name="unitOfWork">删除状态变更的工作单元。</param>
public sealed class MeetingAvailabilityPublisher(IUnitOfWork unitOfWork)
    : IEventPublisher<MeetingAvailabilityChanged>, IScopedDependency<IEventPublisher<MeetingAvailabilityChanged>>
{
    /// <inheritdoc/>
    public void Publish(MeetingAvailabilityChanged fact)
    {
        var state = fact.Operation.Completed ? "deleted" : "deleting";
        foreach (var member in fact.Members)
        {
            if (member.UserId is not Guid account || (member.MembershipState == MeetingMembershipState.Left && member.HiddenFromHistory)) continue;
            var eventId = MeetingDeliveryId.Create(fact.MeetingId, fact.Operation.OperationId, account, "SetMeetingAvailability/" + state);
            unitOfWork.RegisterAdd(new AccountEventTarget(eventId) { UserId = account, MeetingId = fact.MeetingId,
                ParticipantId = member.ID, MembershipRevision = member.MembershipRevision, Type = "SetMeetingAvailability", Availability = state });
        }
    }
}
