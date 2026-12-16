using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.RoomChat.Repository.Sqlite.Database;

namespace RoundTableMeeting.RoomChat.Extension;

public sealed partial class MeetingScene
{
    public Func<string, string?> PolicyOrigin { get; set; } = _ => null;

    public Dictionary<string, int> PendingPolicyCounts()
    {
        using var db = database.Open();
        return db.Set<MeetingDispatch>().Where(job => job.RoutingJson != null && !job.HandedOff)
            .Select(job => job.RoutingJson!).AsEnumerable()
            .Select(json => JsonSerializer.Deserialize<RoutingSnapshot>(json)!)
            .Where(s => s.Origin == PolicyOrigin(s.PolicyId))
            .GroupBy(s => s.PolicyId).ToDictionary(group => group.Key, group => group.Count());
    }

    public sealed record PolicyJob(Guid Id, Guid Room, Guid Generation, Guid Message, bool Routed, Guid[] Pending);

    public PolicyJob[] InspectPolicies(string plugin, string origin)
    {
        using var db = database.Open();
        var rows = db.Set<MeetingDispatch>();
        var jobs = new List<PolicyJob>();
        foreach (var row in rows.Where(r => r.RoutingJson != null && !r.Skipped).ToArray())
        {
            var policy = JsonSerializer.Deserialize<RoutingSnapshot>(row.RoutingJson!)!;
            if (policy.PolicyId != plugin) continue;

            var ids = policy.Derived ?? [];
            var pending = rows.Where(r => ids.Contains(r.Id) && !r.HandedOff).Select(r => r.Id).Order().ToArray();
            if (row.HandedOff && pending.Length == 0) continue;
            if (policy.Origin != origin) throw new InvalidDataException("有待核实的旧聊天路由，请先确认归属。");
            jobs.Add(new(row.Id, row.Room, row.Generation, row.MessageId, row.HandedOff, pending));
        }
        return jobs.OrderBy(j => j.Id).ToArray();
    }

    // 以原路由快照保留受众和终止票据。独立桌面提醒没有列在 Derived 中。
    public void RetirePolicies(string plugin, string origin, Guid ticket, PolicyJob[] jobs)
    {
        using var db = database.Open();
        using var tx = db.Database.BeginTransaction();
        var rows = db.Set<MeetingDispatch>();
        foreach (var job in jobs)
        {
            var row = rows.AsTracking().Single(r => r.Id == job.Id && r.Room == job.Room &&
                r.Generation == job.Generation && r.MessageId == job.Message);
            var policy = JsonSerializer.Deserialize<RoutingSnapshot>(row.RoutingJson!)!;
            if (policy.PolicyId != plugin || policy.Origin != origin) throw new InvalidDataException("路由归属已变化。");
            if (policy.RetiredBy == ticket) continue;
            if (policy.RetiredBy != null || row.HandedOff != job.Routed) throw new InvalidDataException("路由已变化。");
            foreach (var id in job.Pending)
            {
                if (policy.Derived?.Contains(id) != true) throw new InvalidDataException("派生任务不匹配。");
                var child = rows.AsTracking().Single(r => r.Id == id && r.Room == job.Room &&
                    r.Generation == job.Generation && r.MessageId == job.Message && !r.HandedOff);
                child.HandedOff = child.Skipped = true;
            }
            row.HandedOff = row.Skipped = true;
            row.RoutingJson = JsonSerializer.Serialize(policy with { RetiredBy = ticket });
        }
        db.SaveChanges();
        tx.Commit();
    }
}
