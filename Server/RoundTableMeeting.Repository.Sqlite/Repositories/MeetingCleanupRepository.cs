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
    public async Task PurgeAgentDataAsync(Guid meetingId, CancellationToken ct)
    {
        RequireTransaction();
        await dbContext.AgentContextCursors.Where(item => item.MeetingId == meetingId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.CurrentConnectionId, (Guid?)null), ct);
        await dbContext.AgentConnectionSessions.Where(item => item.MeetingId == meetingId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.SupersededByConnectionId, (Guid?)null), ct);
        await dbContext.AgentRecoveryOperations.Where(item => item.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.AgentContextCursors.Where(item => item.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.AgentConnectionSessions.Where(item => item.MeetingId == meetingId).ExecuteDeleteAsync(ct);
    }

    /// <inheritdoc/>
    public async Task DeleteRoomAccessAsync(Guid meetingId, CancellationToken ct)
    {
        RequireTransaction();
        await dbContext.Set<MeetingLifecycleProof>().Where(p => p.MeetingId == meetingId).ExecuteDeleteAsync(ct);
        await dbContext.Set<AccountEventTarget>().Where(e => e.MeetingId == meetingId)
            .ExecuteDeleteAsync(ct);
    }

    private void RequireTransaction()
    {
        if (dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Cleanup requires the meeting deletion transaction.");
    }
}
