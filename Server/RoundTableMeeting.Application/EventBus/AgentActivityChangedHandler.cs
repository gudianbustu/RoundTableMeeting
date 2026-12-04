using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.UnitOfWork;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>依据私聊参与资格为每个网页身份选择活动投影。</summary>
/// <param name="unitOfWork">保存本次状态投递的工作单元。</param>
public sealed class AgentActivityChangedHandler(IUnitOfWork unitOfWork)
    : MemberStatePublisher<AgentActivityChanged>(unitOfWork), IScopedDependency<IEventPublisher<AgentActivityChanged>>
{
    /// <inheritdoc/>
    public override void Publish(AgentActivityChanged fact)
        => Register(fact, "ShowAgentActivity", receiver => fact.PrivateParticipants?.Contains(receiver) == true
            ? fact.PrivateActivity ?? fact.PublicActivity : fact.PublicActivity);
}
