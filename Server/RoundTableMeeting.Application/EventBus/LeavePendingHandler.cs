using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>为获准的请求方生成网页待处理提示。</summary>
public sealed class LeavePendingHandler : IEventHandler<LeaveRequested, ParticipationDelivery>, IScopedDependency<IEventHandler<LeaveRequested, ParticipationDelivery>>
{
    /// <inheritdoc/>
    public ParticipationDelivery Handle(LeaveRequested fact, Guid participantId)
    {
        if (fact.RequestedBy != participantId || participantId == Guid.Empty)
            throw new InvalidOperationException("无权读取该退会请求。");
        const string type = "ShowRequestPending";
        return new(MeetingDeliveryId.Create(fact.MeetingId, fact.RequestId, participantId, type),
            fact.MeetingId, participantId, type, new(fact.TargetParticipantId) { RequestId = fact.RequestId, Action = "leave", State = "pending" });
    }
}
