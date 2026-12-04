using Materal.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <summary>按会议、参会者和页面隔离订阅进度。</summary>
/// <param name="db">会议数据库。</param>
public sealed class WebEventSubscriptions(RoundTableMeetingDbContext db)
    : IWebEventSubscriptions, IScopedDependency<IWebEventSubscriptions>
{
    /// <inheritdoc/>
    public async Task<bool> RegisterAsync(WebEventBinding binding, string? previousConnectionId, CancellationToken ct)
    {
        var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO WebEventSubscriptions (MeetingId, ReceiverId, SubscriptionId, ConnectionId, MembershipRevision, AppliedThrough, StateSnapshotThrough)
            SELECT p.MeetingId, p.ID, {binding.SubscriptionId}, {binding.ConnectionId}, p.MembershipRevision,
                COALESCE((SELECT MAX(Position) FROM WebEventTargets WHERE MeetingId=p.MeetingId
                    AND ReceiverId=p.ID AND MembershipRevision=p.MembershipRevision), 0),
                COALESCE((SELECT MAX(Position) FROM WebEventTargets WHERE MeetingId=p.MeetingId
                    AND ReceiverId=p.ID AND MembershipRevision=p.MembershipRevision), 0)
            FROM MeetingParticipants p
            WHERE p.MeetingId={binding.MeetingId} AND p.ID={binding.ReceiverId} AND p.MembershipState='Joined'
            ON CONFLICT(MeetingId, ReceiverId, SubscriptionId) DO UPDATE SET ConnectionId=excluded.ConnectionId, OfferedPosition=NULL,
                AppliedThrough=CASE WHEN WebEventSubscriptions.MembershipRevision=excluded.MembershipRevision
                    THEN WebEventSubscriptions.AppliedThrough ELSE excluded.AppliedThrough END,
                MembershipRevision=excluded.MembershipRevision, StateSnapshotThrough=excluded.StateSnapshotThrough
            WHERE WebEventSubscriptions.ConnectionId=excluded.ConnectionId OR WebEventSubscriptions.ConnectionId={previousConnectionId}
            """, ct);
        return changed == 1;
    }

    private IQueryable<WebEventSubscription> Current(WebEventBinding binding)
        => db.Set<WebEventSubscription>().Where(s => s.MeetingId == binding.MeetingId && s.ReceiverId == binding.ReceiverId
            && s.SubscriptionId == binding.SubscriptionId && s.ConnectionId == binding.ConnectionId
            && db.MeetingParticipants.Any(p => p.ID == s.ReceiverId && p.MeetingId == s.MeetingId
                && p.MembershipRevision == s.MembershipRevision && p.MembershipState == MeetingMembershipState.Joined));

    /// <inheritdoc/>
    public Task<WebEventReference?> ClosureAsync(WebEventBinding binding, Guid factId, CancellationToken ct)
        => (from s in db.Set<WebEventSubscription>()
            from e in db.Set<WebEventTarget>()
            where s.MeetingId == binding.MeetingId && s.ReceiverId == binding.ReceiverId
                && s.SubscriptionId == binding.SubscriptionId && s.ConnectionId == binding.ConnectionId
                && e.MeetingId == s.MeetingId && e.ReceiverId == s.ReceiverId && e.MembershipRevision == s.MembershipRevision
                && e.SourceId == factId && e.Type == "CloseParticipation"
            select new WebEventReference(e.ID, e.Type, e.SubjectId, null, null)).SingleOrDefaultAsync(ct);

    private IQueryable<WebEventTarget> Pending(WebEventBinding binding)
        => from s in Current(binding)
           from e in db.Set<WebEventTarget>()
           where e.MeetingId == s.MeetingId && e.ReceiverId == s.ReceiverId && e.MembershipRevision == s.MembershipRevision
               && e.Position > s.AppliedThrough
               && (e.StatePayload == null || e.Position > s.StateSnapshotThrough)
           orderby e.Position
           select e;

    /// <inheritdoc/>
    public async Task<WebEventReference?> NextAsync(WebEventBinding binding, CancellationToken ct)
    {
        var entry = await (from e in Pending(binding)
                           from s in Current(binding)
                           orderby e.Position
                           select new { e.ID, e.SourceId, e.Position, e.Type, e.SubjectId, e.StatePayload, s.OfferedPosition }).FirstOrDefaultAsync(ct);
        if (entry is null) return null;
        if (entry.OfferedPosition != entry.Position)
        {
            var offered = await Current(binding).Where(s => s.AppliedThrough < entry.Position && s.OfferedPosition == null)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.OfferedPosition, entry.Position), ct);
            if (offered == 0) return null;
        }
        return new WebEventReference(entry.ID, entry.Type, entry.SubjectId, entry.StatePayload, entry.Type == "ShowRequestPending" ? entry.SourceId : null);
    }

    /// <inheritdoc/>
    public async Task<bool> AcknowledgeAsync(WebEventBinding binding, Guid eventId, CancellationToken ct)
    {
        var target = await db.Set<WebEventTarget>().AsNoTracking().SingleOrDefaultAsync(e => e.ID == eventId
            && e.MeetingId == binding.MeetingId && e.ReceiverId == binding.ReceiverId, ct);
        if (target is null) return false;
        var current = Current(binding).Where(s => s.MembershipRevision == target.MembershipRevision);
        var changed = await current.Where(s => s.OfferedPosition == target.Position && s.AppliedThrough < target.Position)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.AppliedThrough, target.Position)
                .SetProperty(s => s.OfferedPosition, (long?)null), ct);
        return changed == 1 || await current.AnyAsync(s => s.AppliedThrough >= target.Position, ct);
    }
}
