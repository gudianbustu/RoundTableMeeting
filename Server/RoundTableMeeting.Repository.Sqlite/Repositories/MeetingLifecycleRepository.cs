using Materal.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;
namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <inheritdoc/>
public sealed class MeetingLifecycleRepository(RoundTableMeetingDbContext dbContext)
    : IMeetingLifecycleRepository, IScopedDependency<IMeetingLifecycleRepository>
{
    /// <inheritdoc/>
    public Task<MeetingDeletionOperation?> FindDeletionAsync(Guid meetingId, CancellationToken cancellationToken = default)
        => dbContext.Set<MeetingDeletionOperation>().SingleOrDefaultAsync(x => x.MeetingId == meetingId, cancellationToken);
    /// <inheritdoc/>
    public Task<MeetingLeaveOperation?> FindLeaveAsync(Guid meetingId, Guid participantId, Guid operationId, CancellationToken cancellationToken = default)
        => dbContext.Set<MeetingLeaveOperation>().SingleOrDefaultAsync(x => x.MeetingId == meetingId && x.ParticipantId == participantId && x.OperationId == operationId, cancellationToken);
    /// <inheritdoc/>
    public async Task<IReadOnlyList<MeetingLeaveOperation>> ListLeavesAsync(Guid meetingId, CancellationToken cancellationToken = default)
        => await dbContext.Set<MeetingLeaveOperation>().Where(x => x.MeetingId == meetingId).ToArrayAsync(cancellationToken);
    /// <inheritdoc/>
    public Task<bool> HasProofAsync(Guid meetingId, string proofHash, CancellationToken cancellationToken = default)
        => dbContext.Set<MeetingLifecycleProof>().AnyAsync(x => x.MeetingId == meetingId && x.ProofHash == proofHash, cancellationToken);
}
