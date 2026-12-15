using Materal.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <summary>从持久化待办出发，复核收件成员身份和离场代次。</summary>
/// <param name="db">本次操作的数据上下文。</param>
public sealed class SessionInboxRepository(RoundTableMeetingDbContext db) : ISessionInboxRepository, IScopedDependency<ISessionInboxRepository>
{
    /// <inheritdoc/>
    public Task<SessionLeaveDelivery?> PendingLeaveAsync(Guid meetingId, Guid participantId, long removalEpoch, CancellationToken ct)
        => (from delivery in db.Set<SessionLeaveDelivery>().AsNoTracking()
            join member in db.MeetingParticipants on delivery.ParticipantId equals member.ID
            where delivery.MeetingId == meetingId && delivery.ParticipantId == participantId && delivery.RemovalEpoch == removalEpoch
                && member.MeetingId == meetingId && member.RemovalEpoch == removalEpoch && member.MembershipState == MeetingMembershipState.Joined
                && member.AgentRequestId == delivery.RequestId && member.AgentRequest == "leave"
                && db.Meetings.Any(m => m.ID == meetingId && m.LifecycleState == MeetingLifecycleState.Active)
            select delivery).SingleOrDefaultAsync(ct);

    private IQueryable<SessionInboxEntry> Pending(Guid meetingId, Guid participantId, long removalEpoch) =>
        db.Set<SessionInboxEntry>().Where(e => e.MeetingId == meetingId && e.ParticipantId == participantId
            && e.RemovalEpoch == removalEpoch && !e.Completed
            && db.Meetings.Any(m => m.ID == meetingId && m.LifecycleState == MeetingLifecycleState.Active)
            && db.MeetingParticipants.Any(p => p.ID == participantId && p.MeetingId == meetingId
                && p.RemovalEpoch == removalEpoch && p.MembershipState == MeetingMembershipState.Joined));

    private sealed record InboxPosition(Guid ID, long Position);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SessionInboxItem>> PendingAsync(Guid meetingId, Guid participantId, long removalEpoch, int limit, CancellationToken ct)
    {
        // 扩展提供的事件 ID 只用于幂等。按 SQLite 接收顺序领取，避免后续行动越过开局通知。
        var positions = db.Database.SqlQueryRaw<InboxPosition>("SELECT ID, rowid AS Position FROM SessionInboxEntries");
        var rows = from entry in Pending(meetingId, participantId, removalEpoch).AsNoTracking()
                   join position in positions on entry.ID equals position.ID
                   // A claimed meeting action stays open for reply/skip, outside the delivery queue.
                   where !entry.Withdrawn && !(entry.Claimed && entry.Purpose == "ActionRequired" &&
                       db.Set<RoomScene>().Any(s => s.MeetingId == meetingId &&
                           s.Generation == entry.SceneGeneration && s.ExtensionId == "meeting"))
                   orderby position.Position
                   select new SessionInboxItem(entry.ID, entry.Purpose, entry.Guide) { SceneDataJson = entry.SceneDataJson };
        return await rows.Take(limit).ToArrayAsync(ct);
    }

    /// <inheritdoc/>
    public async Task CompleteAsync(Guid meetingId, Guid participantId, long removalEpoch, IReadOnlyCollection<Guid> eventIds, CancellationToken ct)
    {
        if (eventIds.Count == 0) return;
        await Pending(meetingId, participantId, removalEpoch).Where(e => eventIds.Contains(e.ID))
            .ExecuteUpdateAsync(update => update.SetProperty(e => e.Completed, true), ct);
    }
}
