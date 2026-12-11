using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Scenes;

/// <summary>跟踪 Harness 心跳的到期时间，按房间通知场景重新读取名单。</summary>
/// <param name="clock">宿主时钟。</param>
/// <param name="roster">房间成员变更通知。</param>
internal sealed class HarnessPresence(TimeProvider clock, SceneRosterNotifications roster) : BackgroundService
{
    private readonly Dictionary<(Guid Room, Guid Member), DateTimeOffset> deadlines = new();
    private readonly RoundTableMeeting.Domain.Repositories.ChangeSignal changed = new();
    private readonly object gate = new();

    internal bool Observe(Guid room, Guid member, DateTimeOffset seen)
    {
        var deadline = seen + MeetingParticipant.PluginHeartbeatLifetime;
        lock (gate)
        {
            var now = clock.GetUtcNow();
            if (deadline <= now) return false;
            var key = (room, member);
            deadlines.TryGetValue(key, out var previous);
            if (deadline > previous) { deadlines[key] = deadline; changed.Notify(); }
            return true;
        }
    }

    internal async Task<Guid[]> OnlineAsync(RoundTableMeetingDbContext db, Guid room, CancellationToken ct)
    {
        var members = await db.MeetingParticipants.Where(p => p.MeetingId == room &&
            p.ParticipantType == ParticipantType.Agent && p.MembershipState == MeetingMembershipState.Joined &&
            p.PluginSeenAt.HasValue).Select(p => new { p.ID, Seen = p.PluginSeenAt!.Value }).ToArrayAsync(ct);
        var online = new List<Guid>();
        foreach (var member in members)
        {
            if (Observe(room, member.ID, member.Seen)) online.Add(member.ID);
        }
        return online.ToArray();
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var next = changed.Next;
            DateTimeOffset? due;
            Guid[] rooms;
            lock (gate)
            {
                var now = clock.GetUtcNow();
                var expired = deadlines.Where(entry => entry.Value <= now).Select(entry => entry.Key).ToArray();
                foreach (var key in expired) deadlines.Remove(key);
                due = deadlines.Values.Select(d => (DateTimeOffset?)d).Min();
                rooms = expired.Select(key => key.Room).Distinct().ToArray();
            }
            foreach (var room in rooms) await roster.PublishAsync(room);
            await RoundTableMeeting.Domain.Repositories.ChangeSignal.WaitUntilAsync(next, due, clock, stoppingToken);
        }
    }
}
