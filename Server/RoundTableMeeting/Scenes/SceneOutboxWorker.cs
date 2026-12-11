using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.Scenes;

/// <summary>将扩展发件箱交给核心收件箱，持久接收后再发回执。</summary>
/// <param name="catalog">可用场景目录。</param>
/// <param name="scopes">作用域工厂。</param>
/// <param name="logger">运行日志。</param>
internal sealed class SceneOutboxWorker(SceneCatalog catalog,IServiceScopeFactory scopes,ILogger<SceneOutboxWorker> logger) : BackgroundService
{
    private static Task<string?> SceneId(IServiceProvider services, Guid room, Guid generation, CancellationToken ct) =>
        services.GetRequiredService<RoundTableMeetingDbContext>().Set<RoomScene>()
            .Where(s => s.MeetingId == room && s.Generation == generation).Select(s => s.ExtensionId).SingleOrDefaultAsync(ct);

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        do
        {
            try
            {
                catalog.Chat.RoutePending(id => catalog.Entries.GetValueOrDefault(id)?.Extension as ISceneChatDeliveryRule,
                    ex => logger.LogWarning(ex, "房间聊天投递策略失败，将重试"));
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "读取房间聊天待投递消息失败，将重试");
            }
            foreach (var (id, extension) in catalog.Entries.Values.Select(entry => ((string?)entry.Id, entry.Extension))
                .Append((null, catalog.Chat)))
            {
                try
                {
                    foreach (var delivery in extension.Pending())
                    {
                        await using var scope=scopes.CreateAsyncScope();
                        var owner = id ?? await SceneId(scope.ServiceProvider, delivery.Room, delivery.Generation, stoppingToken);
                        if (owner != null) await scope.ServiceProvider.GetRequiredService<SceneRuntime>().Receive(owner,delivery,stoppingToken);
                        extension.Acknowledge(delivery.Id);
                    }
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                { logger.LogWarning(ex,"扩展 {Id} 收件箱交接失败",id); }
                if (extension is not ISceneWebEventSource source) continue;
                try
                {
                    foreach (var message in source.PendingWebEvents())
                    {
                        await using var scope = scopes.CreateAsyncScope();
                        var owner = id ?? await SceneId(scope.ServiceProvider, message.Room, message.Generation, stoppingToken);
                        if (owner != null) await SceneWebHub.DeliverAsync(scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>(),
                            scope.ServiceProvider.GetRequiredService<IHubContext<SceneWebHub>>(),
                            scope.ServiceProvider.GetRequiredService<IHubContext<RoundTableMeeting.RealtimeChat.RoomDirectoryHub>>(), owner, message, stoppingToken);
                        extension.Acknowledge(message.Id);
                    }
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                { logger.LogWarning(ex,"扩展 {Id} 发件箱交接失败",id); }
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
