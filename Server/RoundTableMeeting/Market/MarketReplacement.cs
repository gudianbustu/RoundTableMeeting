using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Scene.Sdk;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scenes;
using static RoundTableMeeting.Market.MarketState;
using static RoundTableMeeting.RoomChat.Extension.MeetingScene;

namespace RoundTableMeeting.Market;

/// <param name="db">核心事务数据库。</param>
/// <param name="catalog">场景与聊天目录。</param>
/// <summary>以核心库提交的票据判断文件和聊天库需要回滚还是向前恢复。</summary>
internal sealed class MarketReplacement(RoundTableMeetingDbContext db, SceneCatalog catalog)
{
    private sealed record Receipt(Snapshot Target, Binding Previous, Guid Ticket, PolicyJob[] Jobs);
    internal static string Origin(Binding owner) => $"{owner.RepositoryId}:{owner.Instance:N}";

    internal string Outbox(Binding owner)
    {
        if (!owner.Installed) return "";
        if (!catalog.Entries.TryGetValue(owner.Id, out var entry)) throw new InvalidDataException("旧实例不可用。");
        var messages = Feature<ISceneOutbox>(entry.Extension)?.Pending().Select(e => e.Id).Order().ToArray() ?? [];
        var events = Feature<ISceneWebEventSource>(entry.Extension)?.PendingWebEvents().Select(e => e.Id).Order().ToArray() ?? [];
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { messages, events })));
    }

    internal async Task<string> InspectAsync(Binding previous, CancellationToken ct)
    {
        var jobs = catalog.Chat.InspectPolicies(previous.Id, Origin(previous));
        return await InspectCoreAsync(previous, jobs, Outbox(previous), ct);
    }

    private IQueryable<RoomScene> Rooms(string id) => db.Set<RoomScene>().Where(r => r.ExtensionId == id &&
        db.Meetings.Any(m => m.ID == r.MeetingId && m.LifecycleState == MeetingLifecycleState.Active));

    private async Task<string> InspectCoreAsync(Binding previous, PolicyJob[] jobs, string? outbox, CancellationToken ct)
    {
        var id = previous.Id;
        var rooms = Rooms(id);
        var snapshot = new
        {
            previous, jobs, outbox,
            rooms = await rooms.OrderBy(r => r.MeetingId).AsNoTracking().ToArrayAsync(ct),
            changes = await db.SceneChanges.Where(c => c.ExtensionId == id).OrderBy(c => c.Position).AsNoTracking().ToArrayAsync(ct),
            tasks = await db.Set<RoomMemberTask>().Where(t => !t.Completed && t.ExtensionId == id)
                .OrderBy(t => t.MeetingId).ThenBy(t => t.ParticipantId).ThenBy(t => t.TaskId).AsNoTracking().ToArrayAsync(ct),
            inbox = await db.Set<SessionInboxEntry>().Where(e => !e.Completed && rooms.Any(r =>
                r.MeetingId == e.MeetingId && r.Generation == e.SceneGeneration)).OrderBy(e => e.ID)
                .Select(e => new { e.ID, e.Claimed, e.Withdrawn, e.SceneGeneration }).ToArrayAsync(ct)
        };
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(snapshot)));
    }

    internal async Task CommitAsync(Plan plan, Snapshot target)
    {
        var previous = plan.Previous!;
        var jobs = catalog.Chat.InspectPolicies(plan.Id, Origin(previous));
        await using var tx = await db.Database.BeginTransactionAsync();
        if (plan.Impact != await InspectCoreAsync(previous, jobs, plan.Outbox, CancellationToken.None))
            throw new InvalidDataException("影响范围已变化，请重新预览换源。");
        var rooms = await Rooms(plan.Id).AsTracking().ToArrayAsync();
        foreach (var room in rooms)
        {
            await db.Set<SessionInboxEntry>().Where(e => e.MeetingId == room.MeetingId &&
                e.SceneGeneration == room.Generation && !e.Completed).ExecuteUpdateAsync(s =>
                s.SetProperty(e => e.Completed, true).SetProperty(e => e.Withdrawn, true));
            room.ExtensionId = null;
            room.Generation = Guid.NewGuid();
        }
        await db.Set<RoomMemberTask>().Where(t => t.ExtensionId == plan.Id && !t.Completed)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Completed, true));
        // Deleted 同时写入 ExtensionId 为空的全房间通知，保留该通知及其他插件通知。
        await db.SceneChanges.Where(c => c.ExtensionId == plan.Id).ExecuteDeleteAsync();
        await db.SaveChangesAsync();
        var payload = JsonSerializer.Serialize(new Receipt(target, previous, plan.Ticket, jobs));
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO MarketSwitch (Slot, Payload) VALUES (1, {payload})");
        await tx.CommitAsync();
    }

    // 准备记录先于目录移动。提交记录与房间、待办在同一个 SQLite 事务落盘。
    internal Task PrepareAsync(Plan plan)
    {
        var payload = JsonSerializer.Serialize(plan);
        return db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO MarketSwitch (Slot, Payload) VALUES (2, {payload})");
    }

    internal Task ClearPreparationAsync() =>
        db.Database.ExecuteSqlRawAsync("DELETE FROM MarketSwitch WHERE Slot = 2");

    internal async Task AbortPreparedAsync(MarketState state)
    {
        var json = await db.Database.SqlQueryRaw<string>("SELECT Payload AS Value FROM MarketSwitch WHERE Slot = 2").SingleOrDefaultAsync();
        if (json == null) return;
        var plan = JsonSerializer.Deserialize<Plan>(json) ?? throw new InvalidDataException("换源准备记录不完整。");
        var snapshot = state.Current;
        if (snapshot.Bindings.SingleOrDefault(b => b.Id == plan.Id) != plan.Previous)
            throw new InvalidDataException("换源准备记录与原实例不匹配。");
        if (snapshot.Plans.Any(p => p.Ticket == plan.Ticket))
            state.Save(snapshot with
            {
                Plans = snapshot.Plans.Where(p => p.Ticket != plan.Ticket).ToArray(),
                Issues = [.. snapshot.Issues, new(plan.Id, "上次换源中断，已恢复原绑定，请重新确认。")]
            });
        await ClearPreparationAsync();
    }

    internal string? RecoveringId { get; private set; }

    internal async Task<bool> FinishAsync(MarketState state)
    {
        await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS MarketSwitch (Slot INTEGER PRIMARY KEY, Payload TEXT NOT NULL)");
        var json = await db.Database.SqlQueryRaw<string>("SELECT Payload AS Value FROM MarketSwitch WHERE Slot = 1").SingleOrDefaultAsync();
        if (json == null) return false;
        var record = JsonSerializer.Deserialize<Receipt>(json) ?? throw new InvalidDataException("换源恢复记录无效。");
        var id = record.Previous.Id;
        if (!MarketManifest.IsId(id) || record.Target.Committed != id)
            throw new InvalidDataException("换源恢复对象不匹配。");
        RecoveringId = id;
        try
        {
            var next = MarketState.RequireCurrent(record.Target).Bindings.Single(b => b.Id == id);
            var marker = Path.Combine(catalog.Root, id, ".market-managed");
            if (next.Instance != record.Ticket || File.ReadAllText(marker) != next.Sha256)
                throw new InvalidDataException("换源目录与提交记录不符，已停止加载。");
            catalog.Chat.RetirePolicies(id, Origin(record.Previous), record.Ticket, record.Jobs);
            state.Save(record.Target);
            state.Files.Commit(id);
            state.Save(state.Current with { Committed = null });
            catalog.Origins[id] = Origin(next);
            await db.Database.ExecuteSqlRawAsync("DELETE FROM MarketSwitch WHERE Slot IN (1, 2)");
            RecoveringId = null;
            return true;
        }
        catch
        {
            catalog.Chat.QuarantinePolicies(record.Jobs);
            throw;
        }
    }
}
