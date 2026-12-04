using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.UnitOfWork;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>向本次切换时的网页成员登记模式和生效边界。</summary>
/// <param name="unitOfWork">与模式变更共用的工作单元。</param>
public sealed class DiscussionModeChangedPublisher(IUnitOfWork unitOfWork)
    : IEventPublisher<DiscussionModeChanged>, IScopedDependency<IEventPublisher<DiscussionModeChanged>>
{
    /// <inheritdoc/>
    public void Publish(DiscussionModeChanged fact)
        => MeetingStatePublisher.Register(unitOfWork, fact.MeetingId, fact.Change.ID, fact.Change.ID, "UpdateDiscussionMode", fact.Members);
}
