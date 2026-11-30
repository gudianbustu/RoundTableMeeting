using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.Application.AgentCollaboration;

/// <inheritdoc/>
public sealed class AgentCollaborationCleanupService(IMeetingCleanupRepository cleanup)
    : IAgentCollaborationCleanupService, IScopedDependency<IAgentCollaborationCleanupService>
{
    /// <inheritdoc/>
    public async Task DeleteForMeetingAsync(Guid meetingId, DateTimeOffset cancelledAtUtc, CancellationToken cancellationToken = default)
    {
        if (await cleanup.ReadStateForCleanupAsync(meetingId, cancellationToken) != MeetingLifecycleState.Deleting)
            throw new InvalidOperationException("Agent cleanup requires a Deleting meeting.");

        var tasks = await cleanup.ListUnfinishedTasksAsync(meetingId, cancellationToken);
        foreach (var task in tasks) task.Cancel(cancelledAtUtc);
        await cleanup.PurgeAgentDataAsync(meetingId, tasks, cancellationToken);
    }
}
