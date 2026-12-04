using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.UnitOfWork;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>在请求事务内登记网页通知和会话待办。</summary>
/// <param name="bus">生成接收端指引的总线。</param>
/// <param name="unitOfWork">提交成员请求和出站投递的工作单元。</param>
public sealed class AgentLeaveRequestedPublisher(IEventBus bus, IUnitOfWork unitOfWork)
    : IEventPublisher<AgentLeaveRequested>, IScopedDependency<IEventPublisher<AgentLeaveRequested>>
{
    /// <inheritdoc/>
    public void Publish(AgentLeaveRequested fact)
    {
        var request = fact.Request;
        var instruction = bus.Project<LeaveRequested, LeaveInstruction>(request, fact.Target.ID);
        unitOfWork.RegisterAdd(new SessionLeaveDelivery(instruction.EventId, request.RequestId, fact.Target, instruction.Guide));
        var notice = bus.Project<LeaveRequested, ParticipationDelivery>(request, fact.Requester.ID);
        unitOfWork.RegisterAdd(WebEventTarget.Create(request.MeetingId, request.RequestId, fact.Requester.ID,
            fact.Requester.MembershipRevision, notice.Type, fact.Target.ID, notice.EventId));
    }
}
