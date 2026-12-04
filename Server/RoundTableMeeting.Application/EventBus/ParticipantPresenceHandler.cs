using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.UnitOfWork;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>按名单更新有权网页上的连接状态。</summary>
/// <param name="unitOfWork">保存本次状态投递的工作单元。</param>
public sealed class ParticipantPresenceHandler(IUnitOfWork unitOfWork)
    : MemberStatePublisher<ParticipantPresenceChanged>(unitOfWork), IScopedDependency<IEventPublisher<ParticipantPresenceChanged>>
{
    /// <inheritdoc/>
    public override void Publish(ParticipantPresenceChanged fact)
        => Register(fact, "UpdateParticipant", _ => fact.Presence);
}
