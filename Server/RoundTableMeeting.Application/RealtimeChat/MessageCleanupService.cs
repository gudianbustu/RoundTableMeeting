using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.Application.RealtimeChat;

/// <inheritdoc/>
public sealed class MessageCleanupService(IMeetingCleanupRepository cleanup)
    : IMessageCleanupService, IScopedDependency<IMessageCleanupService>
{
    /// <inheritdoc/>
    public Task DeleteForMeetingAsync(Guid meetingId, CancellationToken cancellationToken = default)
        => cleanup.PurgeMessagesAsync(meetingId, cancellationToken);
}
