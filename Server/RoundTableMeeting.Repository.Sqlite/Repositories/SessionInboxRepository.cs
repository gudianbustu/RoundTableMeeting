using Materal.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <summary>从持久化待办出发，复核当前成员关系和消息可见范围。</summary>
/// <param name="db">本次操作的数据上下文。</param>
public sealed class SessionInboxRepository(RoundTableMeetingDbContext db) : ISessionInboxRepository, IScopedDependency<ISessionInboxRepository>
{
    private IQueryable<SessionInboxEntry> Pending(Guid meetingId, Guid participantId, long removalEpoch) =>
        db.Set<SessionInboxEntry>().Where(e => e.MeetingId == meetingId && e.ParticipantId == participantId
            && e.RemovalEpoch == removalEpoch && !e.Completed
            && db.Meetings.Any(m => m.ID == meetingId && m.LifecycleState == MeetingLifecycleState.Active)
            && db.MeetingParticipants.Any(p => p.ID == participantId && p.MeetingId == meetingId
                && p.RemovalEpoch == removalEpoch && p.MembershipState == MeetingMembershipState.Joined));

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SessionInboxItem>> PendingAsync(Guid meetingId, Guid participantId, long removalEpoch, int limit, CancellationToken ct)
    {
        var rows = from entry in Pending(meetingId, participantId, removalEpoch).AsNoTracking()
                   join view in db.Set<ParticipantMessageView>() on new { entry.ParticipantId, entry.MeetingId, entry.MessageId }
                       equals new { view.ParticipantId, view.MeetingId, view.MessageId }
                   join message in db.MeetingMessages on entry.MessageId equals message.ID
                   orderby view.Sequence
                   select new SessionInboxItem(entry.ID, new VisibleMessage(message, view.Sequence,
                       db.MeetingParticipants.Where(p => p.ID == message.AuthorParticipantId && p.MeetingId == meetingId)
                           .Select(p => p.DisplayName).FirstOrDefault()), entry.Purpose, entry.Guide);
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
