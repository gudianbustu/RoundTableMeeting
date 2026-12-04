using Materal.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <summary>按当前账号、会议存续、成员代次和可见消息投影复核每一项待投递通知。</summary>
/// <param name="db">订阅和授权数据所在的上下文。</param>
public sealed class AccountEventSubscriptions(RoundTableMeetingDbContext db)
    : IAccountEventSubscriptions, IScopedDependency<IAccountEventSubscriptions>
{
    /// <inheritdoc/>
    public async Task<bool> RegisterAsync(AccountPageBinding binding, string? previousConnectionId, CancellationToken ct)
    {
        var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO AccountPageSubscriptions (UserId,SubscriptionId,ConnectionId,AppliedThrough,RecoveryThrough)
            SELECT {binding.UserId},{binding.SubscriptionId},{binding.ConnectionId},COALESCE(MAX(Position),0),COALESCE(MAX(Position),0)
            FROM AccountEventTargets WHERE UserId={binding.UserId}
            ON CONFLICT(UserId,SubscriptionId) DO UPDATE SET ConnectionId=excluded.ConnectionId,
                RecoveryThrough=CASE WHEN AccountPageSubscriptions.ConnectionId=excluded.ConnectionId
                    THEN AccountPageSubscriptions.RecoveryThrough ELSE excluded.RecoveryThrough END
            WHERE AccountPageSubscriptions.ConnectionId=excluded.ConnectionId OR AccountPageSubscriptions.ConnectionId={previousConnectionId}
            """, ct);
        return count == 1;
    }

    private IQueryable<AccountPageSubscription> Current(AccountPageBinding binding) =>
        db.Set<AccountPageSubscription>().Where(s => s.UserId == binding.UserId && s.SubscriptionId == binding.SubscriptionId
            && s.ConnectionId == binding.ConnectionId);

    private IQueryable<AccountEventTarget> Authorized(Guid account)
        => db.Set<AccountEventTarget>().Where(e => e.UserId == account && (e.Type == "SetMeetingAvailability"
                || (db.Meetings.Any(m => m.ID == e.MeetingId && m.LifecycleState == MeetingLifecycleState.Active)
                && db.MeetingParticipants.Any(p => p.ID == e.ParticipantId && p.MeetingId == e.MeetingId && p.UserId == account
                    && p.MembershipRevision == e.MembershipRevision && (p.MembershipState == MeetingMembershipState.Joined
                        || (e.Type == "UpdateMeetingInfo" && !p.HiddenFromHistory)))
                && (e.Type == "UpdateMeetingInfo" || db.Set<ParticipantMessageView>().Any(v => v.ParticipantId == e.ParticipantId && v.MeetingId == e.MeetingId && v.MessageId == e.MessageId)))));

    /// <inheritdoc/>
    public Task<bool> CanSendAsync(AccountPageBinding binding, Guid eventId, CancellationToken ct)
        => Authorized(binding.UserId).AnyAsync(e => e.ID == eventId && Current(binding).Any(s => s.OfferedPosition == e.Position), ct);

    /// <inheritdoc/>
    public async Task<AccountNotice?> NextAsync(AccountPageBinding binding, CancellationToken ct)
    {
        var next = await (from s in Current(binding)
            from e in Authorized(binding.UserId)
            where e.Position > s.AppliedThrough
            orderby e.Position
            select new { Target = e, s.AppliedThrough, s.OfferedPosition, s.RecoveryThrough,
                VisibleSequence = db.Set<ParticipantMessageView>().Where(v => v.MeetingId == e.MeetingId
                    && v.MessageId == e.MessageId && v.ParticipantId == e.ParticipantId).Select(v => (long?)v.Sequence).FirstOrDefault() }).FirstOrDefaultAsync(ct);
        if (next is null) return null;
        var entry = next.Target;
        var replay = next.OfferedPosition == entry.Position || entry.Position <= next.RecoveryThrough;
        if (next.OfferedPosition != entry.Position)
        {
            var claimed = await Current(binding).Where(s => s.AppliedThrough == next.AppliedThrough && s.OfferedPosition == next.OfferedPosition)
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.OfferedPosition, entry.Position), ct);
            if (claimed != 1) return null;
        }
        return new(entry.ID, entry.Type, entry.MeetingId, entry.MessageId, replay, entry.Availability, next.VisibleSequence);
    }

    /// <inheritdoc/>
    public async Task<bool> AcknowledgeAsync(AccountPageBinding binding, Guid eventId, CancellationToken ct)
    {
        var position = await db.Set<AccountEventTarget>().Where(e => e.UserId == binding.UserId && e.ID == eventId)
            .Select(e => (long?)e.Position).SingleOrDefaultAsync(ct);
        if (position is null) return false;
        var page = Current(binding);
        var updated = await page.Where(s => s.OfferedPosition == position && s.AppliedThrough < position)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.AppliedThrough, position.Value).SetProperty(s => s.OfferedPosition, (long?)null), ct);
        return updated == 1 || await page.AnyAsync(s => s.AppliedThrough >= position, ct);
    }
}
