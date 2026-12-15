using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.Scenes;

/// <summary>按房间顺序交接已提交的生命周期变更，启动时恢复未完成的交接。</summary>
/// <param name="catalog">已安装的场景。</param>
/// <param name="roster">房间名单刷新通知。</param>
/// <param name="scopes">读取已提交记录的独立作用域。</param>
/// <param name="logger">交接失败日志。</param>
internal sealed class SceneRoomChanges(SceneCatalog catalog, SceneRosterNotifications roster, IServiceScopeFactory scopes,
    ILogger<SceneRoomChanges> logger) : BackgroundService, IRoomChangeListener
{
    private readonly KeyedLock<Guid> rooms = new();
    private readonly ChangeSignal retry = new();

    /// <inheritdoc/>
    public async Task CommittedAsync(Guid room)
    {
        if (!await DeliverAsync(room, CancellationToken.None, refreshRoster: true)) retry.Notify();
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var next = retry.Next;
            var failed = false;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
                var pending = await db.SceneChanges.Select(change => change.Room).Distinct().ToArrayAsync(stoppingToken);
                foreach (var room in pending)
                    failed |= !await DeliverAsync(room, stoppingToken, refreshRoster: false);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                failed = true;
                logger.LogWarning(error, "读取场景生命周期通知失败");
            }
            if (failed) await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            else await next.WaitAsync(stoppingToken);
        }
    }

    private async Task<bool> DeliverAsync(Guid room, CancellationToken ct, bool refreshRoster)
    {
        using var traffic = catalog.Traffic.TryEnter();
        if (traffic == null) return false; // 核心事务已有通知记录，切换后由现有交接流程重试。
        try
        {
            await using var lease = await rooms.AcquireAsync(room, ct);
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
            var pending = await db.SceneChanges.Where(change => change.Room == room)
                .OrderBy(change => change.Position).ToArrayAsync(ct);
            var blocked = new HashSet<string?>();
            var refresh = false;
            foreach (var change in pending)
            {
                if (blocked.Contains(change.ExtensionId)) continue;
                try
                {
                    var notice = JsonSerializer.Deserialize<SceneNotice>(change.Payload)!;
                    if (notice.Kind is "memberLeft" or "exit" or "roomDeleted")
                        await scope.ServiceProvider.GetRequiredService<SceneActivities>().End(room, work =>
                            notice.Kind == "roomDeleted" || work.Generation == notice.Generation &&
                            (notice.Kind == "exit" || work.Peer == notice.Member || work.Member == notice.Member &&
                                (!notice.Agents.TryGetValue(work.Member, out var epoch) || work.Epoch < epoch)));
                    refresh |= notice.Kind is "memberJoined" or "memberLeft";
                    if (change.ExtensionId is null) catalog.Chat.Notify(notice);
                    else catalog.Entries[change.ExtensionId].Extension.Notify(notice);
                    await db.SceneChanges.Where(row => row.Position == change.Position).ExecuteDeleteAsync(ct);
                }
                catch (Exception error) when (!ct.IsCancellationRequested)
                {
                    blocked.Add(change.ExtensionId);
                    logger.LogWarning(error, "房间 {Room} 扩展 {Extension} 生命周期交接失败", room, change.ExtensionId);
                }
            }
            if (refreshRoster && refresh) await roster.PublishAsync(room);
            return blocked.Count == 0;
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(error, "交接房间 {Room} 生命周期通知失败", room);
            return false;
        }
    }
}
