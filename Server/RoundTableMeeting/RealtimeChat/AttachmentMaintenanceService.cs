using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Domain.UnitOfWork;
namespace RoundTableMeeting.RealtimeChat;

/// <summary>附件维护服务。</summary>
/// <param name="scopes">服务为后台操作创建独立依赖注入作用域的工厂。</param>
/// <param name="store">附件存储。</param>
/// <param name="time">提供当前时间的时钟。</param>
/// <param name="logger">用于记录该组件运行情况的日志服务。</param>
public sealed class AttachmentMaintenanceService(IServiceScopeFactory scopes, IAttachmentStore store,
    TimeProvider time, ILogger<AttachmentMaintenanceService> logger) : BackgroundService
{
    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try { await CleanAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogError("Attachment cleanup failed. ExceptionType: {ExceptionType}", ex.GetType().Name); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
    /// <summary>清理已到期的附件记录和残留文件。</summary>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    public async Task CleanAsync(CancellationToken ct)
    {
        var cutoff = time.GetUtcNow().AddHours(-24);
        await using var scan = scopes.CreateAsyncScope();
        var candidates = await scan.ServiceProvider.GetRequiredService<IMeetingAttachmentRepository>().ExpiredAsync(cutoff, ct);
        foreach (var candidate in candidates)
        {
            await using var scope = scopes.CreateAsyncScope();
            var repo = scope.ServiceProvider.GetRequiredService<IMeetingAttachmentRepository>();
            await scope.ServiceProvider.GetRequiredService<IMeetingTransactionService>().RunAsync(async token =>
            {
                var item = await repo.FindAsync(candidate.MeetingId, candidate.ID, token);
                if (item is null || item.State != "staged" || item.CreatedAtUtc >= cutoff) return false;
                store.Delete(item.MeetingId, item.StorageKey);
                scope.ServiceProvider.GetRequiredService<IUnitOfWork>().RegisterDelete(item); return true;
            }, ct);
        }
        foreach (var orphan in store.ListOldFiles(cutoff))
        {
            await using var scope = scopes.CreateAsyncScope();
            var repo = scope.ServiceProvider.GetRequiredService<IMeetingAttachmentRepository>();
            await scope.ServiceProvider.GetRequiredService<IMeetingTransactionService>().RunAsync(async token =>
            {
                if (await repo.FindStorageAsync(orphan.MeetingId, orphan.StorageKey, token) is not null) return false;
                store.Delete(orphan.MeetingId, orphan.StorageKey); return true;
            }, ct);
        }
    }
}
