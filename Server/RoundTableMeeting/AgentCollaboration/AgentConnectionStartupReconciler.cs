using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Domain.AgentCollaboration;
using RoundTableMeeting.Application.AgentCollaboration;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>Agent连接启动状态核对服务。</summary>
/// <param name="scopes">服务为后台操作创建独立依赖注入作用域的工厂。</param>
/// <param name="options">Agent协作配置项。</param>
/// <param name="time">提供当前时间的时钟。</param>
/// <param name="registry">Agent连接登记表。</param>
/// <param name="logger">用于记录该组件运行情况的日志服务。</param>
/// <param name="notifications">连接变更信号。</param>
/// <param name="activityTracker">纯内存 Agent 活动状态跟踪器。</param>
public sealed class AgentConnectionStartupReconciler(
    IServiceScopeFactory scopes,
    AgentCollaborationOptions options,
    TimeProvider time,
    IAgentConnectionRegistry registry,
    ILogger<AgentConnectionStartupReconciler> logger,
    CommittedNotifications notifications,
    AgentActivityTracker? activityTracker = null) : BackgroundService
{
    /// <inheritdoc/>
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await ReconcileAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var signal = notifications.Recovery;
        if (activityTracker != null) activityTracker.DeadlineChanged += signal.Notify;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var change = signal.Next;
                DateTimeOffset? due;
                try { due = await ScanAsync(stoppingToken); }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Agent connection reconciliation failed");
                    due = time.GetUtcNow().AddSeconds(options.RecoveryScanIntervalSeconds);
                }
                await ChangeSignal.WaitUntilAsync(change, due, time, stoppingToken);
            }
        }
        finally { if (activityTracker != null) activityTracker.DeadlineChanged -= signal.Notify; }
    }

    /// <summary>扫描连接并收敛过期或失去传输绑定的状态。</summary>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    public Task ReconcileAsync(CancellationToken cancellationToken = default) => ScanAsync(cancellationToken);

    private async Task<DateTimeOffset?> ScanAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAgentRecoveryRepository>();
        DateTimeOffset? nextExpiry = null;
        Guid? afterId = null;
        while (true)
        {
            var batch = await repository.ListUnsettledBatchAsync(afterId, 100, cancellationToken);
            if (batch.Count == 0) break;
            foreach (var connection in batch)
            {
                if (connection.Transport != RoundTableMeeting.Domain.Entities.AgentConnectionSession.ParticipantSequenceTransport) continue;
                if (connection.LeaseExpiresAtUtc > time.GetUtcNow() &&
                    registry.IsRegistered(connection.MeetingId, connection.ParticipantId, connection.ID, connection.McpTransportBinding))
                {
                    if (nextExpiry == null || connection.LeaseExpiresAtUtc < nextExpiry) nextExpiry = connection.LeaseExpiresAtUtc;
                    continue;
                }
                await using var itemScope = scopes.CreateAsyncScope();
                await itemScope.ServiceProvider.GetRequiredService<CurrentMcpSessionService>().ReconcileConnectionAsync(
                    new AgentConnectionRegistration(connection.MeetingId, connection.ParticipantId, connection.ID, connection.McpTransportBinding)
                    { ConnectionGeneration = connection.ConnectionGeneration, BindingVersion = connection.BindingVersion }, cancellationToken: cancellationToken);
            }
            afterId = batch[^1].ID;
        }
        if (activityTracker is not null)
            await activityTracker.ExpireAsync(cancellationToken);
        var activityExpiry = activityTracker?.NextExpiry;
        return nextExpiry == null || activityExpiry < nextExpiry ? activityExpiry : nextExpiry;
    }
}
