using Microsoft.EntityFrameworkCore;
using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <inheritdoc/>
public sealed class MeetingRepository : IMeetingRepository, IScopedDependency<IMeetingRepository>
{
    private readonly RoundTableMeetingDbContext dbContext;
    /// <inheritdoc/>
    public Task<Dictionary<Guid, int>> CountTasksAsync(Guid userId, CancellationToken ct) =>
        (from task in dbContext.Set<RoomMemberTask>()
         join member in dbContext.MeetingParticipants on task.ParticipantId equals member.ID
         where member.UserId == userId && member.MembershipState == MeetingMembershipState.Joined &&
            !task.Completed
         group task by task.MeetingId into tasks
         select new { Room = tasks.Key, Count = tasks.Count() }).ToDictionaryAsync(x => x.Room, x => x.Count, ct);
    /// <summary>初始化会议仓储。</summary>
    /// <param name="dbContext">用于读写数据库的 EF Core 上下文。</param>
    public MeetingRepository(RoundTableMeetingDbContext dbContext) => this.dbContext = dbContext;
    /// <inheritdoc/>
    public Task<Meeting?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => dbContext.Set<Meeting>().SingleOrDefaultAsync(x => x.ID == id, cancellationToken);
    /// <inheritdoc/>
    public Task<Meeting?> FindActiveByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => dbContext.Set<Meeting>().AsNoTracking().SingleOrDefaultAsync(x => x.ID == id && x.LifecycleState == MeetingLifecycleState.Active, cancellationToken);
    /// <inheritdoc/>
    public Task<Meeting?> FindActiveByCodeAsync(Guid code, CancellationToken cancellationToken = default)
        => dbContext.Set<Meeting>().AsNoTracking().SingleOrDefaultAsync(x => x.MeetingCode == code && x.LifecycleState == MeetingLifecycleState.Active, cancellationToken);
    /// <inheritdoc/>
    public async Task<IReadOnlyList<(Meeting Meeting, MeetingParticipant Participant)>> ListForUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var rows = await (from meeting in dbContext.Set<Meeting>().AsNoTracking()
                          join participant in dbContext.Set<MeetingParticipant>().AsNoTracking() on meeting.ID equals participant.MeetingId
                          where meeting.LifecycleState == MeetingLifecycleState.Active && participant.UserId == userId
                          select new { Meeting = meeting, Participant = participant }).ToListAsync(cancellationToken);
        rows = rows.OrderBy(row => row.Participant.MembershipState == MeetingMembershipState.Joined ? row.Participant.DirectoryPosition ?? int.MaxValue : int.MaxValue).ThenByDescending(row => row.Participant.JoinedAtUtc).ThenBy(row => row.Meeting.ID).ToList();
        return rows.Select(row => (row.Meeting, row.Participant)).ToArray();
    }
    /// <inheritdoc/>
    public async Task<bool> MoveForUserAsync(Guid userId, Guid meetingId, Guid targetId, bool after, CancellationToken ct)
    {
        var rows = (await ListForUserAsync(userId, ct)).Select(row => row.Participant)
            .Where(p => p.MembershipState == MeetingMembershipState.Joined).ToList();
        var moved = rows.Find(p => p.MeetingId == meetingId);
        var target = rows.Find(p => p.MeetingId == targetId);
        if (moved is null || target is null || moved == target) return false;
        rows.Remove(moved);
        rows.Insert(rows.IndexOf(target) + (after ? 1 : 0), moved);
        for (var index = 0; index < rows.Count; index++)
        {
            var member = rows[index];
            if (member.DirectoryPosition == index) continue;
            await dbContext.Set<MeetingParticipant>().Where(p => p.ID == member.ID && p.UserId == userId)
                .ExecuteUpdateAsync(update => update.SetProperty(p => p.DirectoryPosition, index), ct);
        }
        return true;
    }
    /// <inheritdoc/>
    public Task<MeetingCreationReceipt?> FindReceiptAsync(Guid creatorUserId, Guid requestId, CancellationToken cancellationToken = default)
        => dbContext.Set<MeetingCreationReceipt>().SingleOrDefaultAsync(x => x.CreatorUserId == creatorUserId && x.CreationRequestId == requestId, cancellationToken);
    /// <inheritdoc/>
    public async Task<IReadOnlyList<Meeting>> ListDeletingAsync(CancellationToken cancellationToken = default)
        => await dbContext.Set<Meeting>().AsNoTracking().Where(x => x.LifecycleState == MeetingLifecycleState.Deleting).ToListAsync(cancellationToken);
    /// <inheritdoc/>
    public Task<MeetingCreationReceipt?> FindActiveReceiptByMeetingIdAsync(Guid meetingId, CancellationToken cancellationToken = default)
        => dbContext.Set<MeetingCreationReceipt>().SingleOrDefaultAsync(x => x.MeetingId == meetingId && x.State == MeetingCreationReceiptState.Active, cancellationToken);
    /// <inheritdoc/>
    public async Task<IReadOnlyList<MeetingCreationReceipt>> ListExpiredDeletedReceiptsAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken = default)
    {
        var deleted = await dbContext.Set<MeetingCreationReceipt>()
            .Where(x => x.State == MeetingCreationReceiptState.Deleted && x.ExpiresAtUtc != null)
            .ToListAsync(cancellationToken);
        return deleted.Where(receipt => receipt.ExpiresAtUtc <= nowUtc).ToArray();
    }
}
