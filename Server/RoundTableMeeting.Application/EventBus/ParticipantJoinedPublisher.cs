using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.UnitOfWork;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>在准入事务中登记入会事实及其授权网页接收身份。</summary>
/// <param name="bus">为每个接收者派生独立输出的总线。</param>
/// <param name="unitOfWork">与成员资格变更一并提交的工作单元。</param>
public sealed class ParticipantJoinedPublisher(IEventBus bus, IUnitOfWork unitOfWork) : IEventPublisher<ParticipantJoined>, IScopedDependency<IEventPublisher<ParticipantJoined>>
{
    /// <inheritdoc/>
    public void Publish(ParticipantJoined joined)
    {
        var fact = joined.Fact;
        unitOfWork.RegisterAdd(fact);
        foreach (var receiver in joined.ExistingMembers.Where(p => p.ID != joined.Participant.ID).Append(joined.Participant))
        {
            if (receiver.MeetingId != fact.MeetingId || receiver.ParticipantType != ParticipantType.Human || receiver.MembershipState != MeetingMembershipState.Joined) continue;
            var notice = bus.Project<ParticipantJoined, ParticipationDelivery>(joined, receiver.ID);
            unitOfWork.RegisterAdd(WebEventTarget.Create(fact.MeetingId, fact.ID, receiver.ID, receiver.MembershipRevision, notice.Type, fact.ParticipantId, notice.EventId));
        }
    }
}
