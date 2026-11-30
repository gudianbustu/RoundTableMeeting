using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.Application.RealtimeChat;

/// <inheritdoc/>
public sealed class MessageEventRecoveryService(IMessageEventDeliveryRepository deliveries, IMeetingTransactionService transactions, TimeProvider timeProvider)
    : IMessageEventRecoveryService, IScopedDependency<IMessageEventRecoveryService>
{
    /// <inheritdoc/>
    public Task<bool> ResumeAsync(Guid deliveryId, CancellationToken cancellationToken = default)
        => transactions.RunAsync(async token =>
        {
            var row = await deliveries.FindWithMeetingAsync(deliveryId, token);
            if (row is not { } found || found.MeetingState != MeetingLifecycleState.Active
                || found.Delivery.State != MessageEventDeliveryState.Suspended) return false;

            found.Delivery.Resume(timeProvider.GetUtcNow());
            return true;
        }, cancellationToken);
}
