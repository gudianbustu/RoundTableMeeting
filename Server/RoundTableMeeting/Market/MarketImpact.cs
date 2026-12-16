using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;
using RoundTableMeeting.Scenes;
using static RoundTableMeeting.RoomChat.Extension.MeetingScene;

namespace RoundTableMeeting.Market;

/// <summary>检查站点内仍依赖某一扩展的活动房间、任务、消息和事件。</summary>
/// <param name="db">当前站点的业务库。</param>
/// <param name="catalog">已加载的场景及公屏服务。</param>
internal sealed class MarketImpact(RoundTableMeetingDbContext db, SceneCatalog catalog)
{
    internal MarketReplacement Replacement { get; } = new(db, catalog);

    internal sealed record Usage(int RoomCount, int EventCount);

    internal async Task<Dictionary<string, Usage>> ReadAsync(CancellationToken ct)
    {
        var rooms = await db.Set<RoomScene>().Where(s => s.ExtensionId != null &&
                db.Meetings.Any(m => m.ID == s.MeetingId && m.LifecycleState == MeetingLifecycleState.Active))
            .GroupBy(s => s.ExtensionId!).Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        var pending = await db.SceneChanges.Where(s => s.ExtensionId != null)
            .Select(s => s.ExtensionId!).Concat(db.Set<RoomMemberTask>().Where(t => !t.Completed &&
                db.Meetings.Any(m => m.ID == t.MeetingId && m.LifecycleState == MeetingLifecycleState.Active))
                .Select(t => t.ExtensionId))
            .GroupBy(id => id).Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        foreach (var (id, count) in catalog.Chat.PendingPolicyCounts())
            pending[id] = pending.GetValueOrDefault(id) + count;
        return rooms.Keys.Union(pending.Keys).ToDictionary(id => id,
            id => new Usage(rooms.GetValueOrDefault(id), pending.GetValueOrDefault(id)));
    }

    internal static int Outbox(ISceneExtension extension) =>
        (Feature<ISceneOutbox>(extension)?.Pending().Count ?? 0)
        + (Feature<ISceneWebEventSource>(extension)?.PendingWebEvents().Count ?? 0);

    internal async Task RequireFreeAsync(string id, CancellationToken ct)
    {
        var usage = (await ReadAsync(ct)).GetValueOrDefault(id);
        if (usage is { RoomCount: > 0 }) throw new InvalidDataException("仍有房间使用该插件，请先由房主切换场景。");
        if (usage is { EventCount: > 0 } || catalog.Entries.TryGetValue(id, out var entry) && Outbox(entry.Extension) != 0)
            throw new InvalidDataException("仍有该插件的待处理任务或事件，暂时不能卸载。");
    }
}
