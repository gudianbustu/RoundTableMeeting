using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.Scenes;

/// <summary>将扩展发件箱交给核心收件箱，持久接收后再发回执。</summary>
/// <param name="catalog">可用场景目录。</param>
/// <param name="scopes">作用域工厂。</param>
/// <param name="logger">运行日志。</param>
internal sealed class SceneOutboxWorker(SceneCatalog catalog,IServiceScopeFactory scopes,ILogger<SceneOutboxWorker> logger) : BackgroundService
{
    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        do
        {
            foreach (var entry in catalog.Entries.Values)
            {
                try
                {
                    foreach (var delivery in entry.Extension.Pending())
                    {
                        await using var scope=scopes.CreateAsyncScope();
                        await scope.ServiceProvider.GetRequiredService<SceneRuntime>().Receive(entry.Id,delivery,stoppingToken);
                        entry.Extension.Acknowledge(delivery.Id);
                    }
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                { logger.LogWarning(ex,"扩展 {Id} 收件箱交接失败",entry.Id); }
                if (entry.Extension is not ISceneWebEventSource source) continue;
                try
                {
                    foreach (var message in source.PendingWebEvents())
                    {
                        await using var scope = scopes.CreateAsyncScope();
                        await SceneWebHub.DeliverAsync(scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>(),
                            scope.ServiceProvider.GetRequiredService<IHubContext<SceneWebHub>>(),
                            scope.ServiceProvider.GetRequiredService<IHubContext<RoundTableMeeting.RealtimeChat.RoomDirectoryHub>>(), entry.Id, message, stoppingToken);
                        entry.Extension.Acknowledge(message.Id);
                    }
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                { logger.LogWarning(ex,"扩展 {Id} 发件箱交接失败",entry.Id); }
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
