using Materal.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <inheritdoc/>
public sealed class MeetingCleanupRepository(RoundTableMeetingDbContext dbContext)
    : IMeetingCleanupRepository, IScopedDependency<IMeetingCleanupRepository>
{
    /// <inheritdoc/>
    public Task<MeetingLifecycleState?> ReadStateForCleanupAsync(Guid meetingId, CancellationToken ct)
    {
        RequireTransaction();
        return dbContext.Meetings.Where(m => m.ID == meetingId)
            .Select(m => (MeetingLifecycleState?)m.LifecycleState).SingleOrDefaultAsync(ct);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AgentReplyTask>> ListUnfinishedTasksAsync(Guid meetingId, CancellationToken ct)
        => await dbContext.AgentReplyTasks.AsTracking()
            .Where(task => task.MeetingId == meetingId && task.State != AgentReplyTaskState.Replied && task.State != AgentReplyTaskState.Cancelled)
            .ToArrayAsync(ct);

    /// <inheritdoc/>
    public async Task PurgeAgentDataAsync(Guid meetingId, IReadOnlyList<AgentReplyTask> cancelledTasks, CancellationToken ct)
    {
        RequireTransaction();
        // 先写入取消状态；外层事务仍需跟踪删除操作，不能清空整个 ChangeTracker。
        await dbContext.SaveChangesAsync(ct);
        foreach (var task in cancelledTasks) dbContext.Entry(task).State = EntityState.Detached;
        await dbContext.AgentContextCursors.Where(item => item.MeetingId == meetingId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.CurrentConnectionId, (Guid?)null), ct);
        await dbContext.AgentReplyTasks.Where(item => item.MeetingId == meetingId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.CurrentAttemptId, (Guid?)null)
                .SetProperty(item => item.ParentTaskId, (Guid?)null), ct);
        await dbContext.AgentTaskDeliveryAttempts.Where(item => item.MeetingId == meetingId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ReplacementAttemptId, (Guid?)null), ct);
        await dbContext.AgentConnectionSessions.Where(item => item.MeetingId == meetingId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.SupersededByConnectionId, (Guid?)null), ct);
        await dbContext.AgentRecoveryOperations.Where(item => item.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.AgentInitialContextDeliveries.Where(item => item.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.AgentTaskDeliveryAttempts.Where(item => item.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.AgentReplyTasks.Where(item => item.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.AgentContextCursors.Where(item => item.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.AgentConnectionSessions.Where(item => item.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.AgentCollaborationBoundaries.Where(item => item.MeetingId == meetingId).ExecuteDeleteAsync(ct);
    }

    /// <inheritdoc/>
    public async Task PurgeMessagesAsync(Guid meetingId, CancellationToken ct)
    {
        RequireTransaction();
        await dbContext.Set<MeetingLifecycleProof>().Where(p => p.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.Set<AccountEventTarget>().Where(e => e.MeetingId == meetingId)
            .ExecuteDeleteAsync(ct);
        await dbContext.MessageEventDeliveries
            .Where(delivery => dbContext.MessageAppendedEvents.Any(evt => evt.ID == delivery.EventId && evt.MeetingId == meetingId))
            .ExecuteDeleteAsync(ct);
        await dbContext.MessageAppendedEvents.Where(evt => evt.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.MessageMentions.Where(mention => mention.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.Set<MeetingAttachment>().Where(x => x.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.Set<ParticipantMessageView>().Where(x => x.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.Set<ParticipantMessageCounter>().Where(x => x.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.MeetingMessages.Where(message => message.MeetingId == meetingId).ExecuteDeleteAsync(ct);
    }

    private void RequireTransaction()
    {
        if (dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Cleanup requires the meeting deletion transaction.");
    }
}
