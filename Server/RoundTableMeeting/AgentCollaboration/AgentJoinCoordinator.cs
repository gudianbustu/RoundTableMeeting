using RoundTableMeeting.Abstraction.Services;

namespace RoundTableMeeting.AgentCollaboration;

/// <inheritdoc/>
public sealed class AgentJoinCoordinator : IAgentJoinCoordinator
{
    private readonly KeyedLock<(Guid Room, string Name)> locks = new();

    /// <inheritdoc/>
    public ValueTask<IAsyncDisposable> AcquireAsync(Guid meetingId, string normalizedDisplayName, CancellationToken cancellationToken = default)
        => locks.AcquireAsync((meetingId, normalizedDisplayName), cancellationToken);
}
