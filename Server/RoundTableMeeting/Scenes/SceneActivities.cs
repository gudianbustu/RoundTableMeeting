using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.AgentCollaboration;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;
using System.Text.Json;

namespace RoundTableMeeting.Scenes;

/// <summary>按收件身份投影已提交的 Agent 活动并推送给场景。</summary>
/// <param name="db">当前房间数据库。</param>
/// <param name="catalog">已加载的场景。</param>
/// <param name="hub">页面实时通道。</param>
/// <param name="tracker">连接活动快照。</param>
/// <param name="logger">通知失败日志。</param>
internal sealed class SceneActivities(RoundTableMeetingDbContext db, SceneCatalog catalog,
    IHubContext<SceneWebHub> hub, AgentActivityTracker tracker, ILogger<SceneActivities> logger)
{
    internal static SceneAgentActivity TaskState(SessionInboxEntry row, string state, long version)
    {
        var recipients = row.ActivityRecipients switch
        {
            "*" => null,
            null => new[] { row.ParticipantId },
            var json => JsonSerializer.Deserialize<Guid[]>(json)
        };
        return new(row.ParticipantId, row.ID, state, version, recipients);
    }

    internal async Task<object> Snapshot(Guid room, Guid generation, Guid user, CancellationToken ct)
    {
        using var transaction = await db.Database.BeginTransactionAsync(ct);
        var members = db.MeetingParticipants.Where(p => p.MeetingId == room && p.MembershipState == MeetingMembershipState.Joined
            && db.Meetings.Any(r => r.ID == room && r.LifecycleState == MeetingLifecycleState.Active));
        var viewer = await members.Where(p => p.UserId == user && p.ParticipantType == ParticipantType.Human)
            .Select(p => (Guid?)p.ID).SingleOrDefaultAsync(ct) ?? throw new BadHttpRequestException("房间成员身份失效。",404);
        if (!await db.Set<RoomScene>().AnyAsync(s => s.MeetingId == room && s.Generation == generation, ct))
            throw new BadHttpRequestException("场景已切换。",409);
        var rows = await (from row in db.Set<SessionInboxEntry>() join p in members on row.ParticipantId equals p.ID
            where row.MeetingId == room && row.SceneGeneration == generation && row.RemovalEpoch == p.RemovalEpoch &&
                !row.Completed && !row.Withdrawn && row.Purpose == "ActionRequired" select row).AsNoTracking().ToArrayAsync(ct);
        var agents = await members.Where(p => p.ParticipantType == ParticipantType.Agent).Select(p => p.ID).ToArrayAsync(ct);
        var connections = tracker.GetSnapshot(room, viewer).ToDictionary(x => x.ParticipantId);
        return agents.Select(id => connections.TryGetValue(id, out var a)
                ? new SceneAgentActivity(id, null, a.State, a.Revision, null)
                : new SceneAgentActivity(id, null, "offline", 0, null))
            .Concat(rows.Select(r => TaskState(r, r.Claimed ? "processing" : "pending", r.Claimed ? 2 : 1))
                .Where(a => a.Recipients == null || a.Recipients.Contains(viewer))).ToArray();
    }

    internal async Task Transition(Guid room, Guid member, long epoch, Guid eventId, bool complete, CancellationToken ct)
    {
        var query = db.Set<SessionInboxEntry>().Where(r => r.MeetingId == room && r.ParticipantId == member
            && r.RemovalEpoch == epoch && r.ID == eventId && !r.Completed && !r.Withdrawn
            && db.Meetings.Any(m => m.ID == room && m.LifecycleState == MeetingLifecycleState.Active)
            && db.MeetingParticipants.Any(p => p.ID == member && p.MeetingId == room && p.RemovalEpoch == epoch
                && p.MembershipState == MeetingMembershipState.Joined));
        var row = await query.AsNoTracking().SingleOrDefaultAsync(ct);
        if (row is null) return;
        if (complete)
        {
            if (await query.ExecuteUpdateAsync(s => s.SetProperty(r => r.Completed, true),ct) == 0) return;
        }
        else if (row.SceneGeneration is null || row.Purpose != "ActionRequired" || row.Claimed ||
            await query.Where(r => !r.Claimed).ExecuteUpdateAsync(s => s.SetProperty(r => r.Claimed,true),ct) == 0) return;
        if (row.SceneGeneration is Guid generation && row.Purpose == "ActionRequired")
            await Publish(room, generation, TaskState(row, complete ? "completed" : "processing", complete ? 3 : 2));
    }

    internal async Task Publish(Guid room, Guid? generation, SceneAgentActivity activity)
    {
        try
        {
            var scene = await db.Set<RoomScene>().AsNoTracking().SingleOrDefaultAsync(s => s.MeetingId == room &&
                db.Meetings.Any(m => m.ID == room && m.LifecycleState == MeetingLifecycleState.Active));
            if (scene?.ExtensionId is not string id || generation.HasValue && generation != scene.Generation ||
                !catalog.Entries.TryGetValue(id, out var entry)) return;
            catalog.Notify(entry,new("agent.activity",room,scene.Generation,activity.Member) { Activity = activity });
            var members = db.MeetingParticipants.Where(m => m.MeetingId == room && m.UserId.HasValue &&
                m.ParticipantType == ParticipantType.Human && m.MembershipState == MeetingMembershipState.Joined);
            if (activity.Recipients is { } recipients)
                members = members.Where(m => recipients.Contains(m.ID));
            var users = await members.Select(m => m.UserId!.Value).Distinct().ToArrayAsync();
            if (users.Length > 0)
                await hub.Clients.Groups(users.Select(u => SceneWebHub.Group(room,scene.Generation,u)).ToArray())
                    .SendAsync("agentActivity",activity);
        }
        catch (Exception ex) { logger.LogWarning(ex,"无法推送房间 {Room} 的 Agent 活动",room); }
    }
}
