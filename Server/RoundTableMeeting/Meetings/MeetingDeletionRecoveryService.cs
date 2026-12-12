using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Abstraction.Contracts.EventBus;

using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.UnitOfWork;
using RoundTableMeeting.RealtimeChat;

namespace RoundTableMeeting.Meetings;

/// <summary>会议删除恢复服务。</summary>
/// <param name="scopeFactory">服务为后台操作创建独立依赖注入作用域的工厂。</param>
/// <param name="signal">操作的通知信号。</param>
/// <param name="timeProvider">提供当前时间的时钟。</param>
/// <param name="realtimeTermination">会议实时终止服务。</param>
/// <param name="realtimeGate">会议实时并发访问控制。</param>
/// <param name="agentConnections">Agent连接登记表。</param>
/// <param name="logger">用于记录该组件运行情况的日志服务。</param>
public sealed class MeetingDeletionRecoveryService(
    IServiceScopeFactory scopeFactory,
    MeetingDeletionSignal signal,
    TimeProvider timeProvider,
    IMeetingRealtimeTermination realtimeTermination,
    IMeetingRealtimeGate realtimeGate,
    IAgentConnectionRegistry agentConnections,
    ILogger<MeetingDeletionRecoveryService> logger) : BackgroundService
{
    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var complete = await RecoverAsync(stoppingToken);
                await signal.WaitAsync(complete ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(30), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task<bool> RecoverAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scanScope = scopeFactory.CreateAsyncScope();
            var repository = scanScope.ServiceProvider.GetRequiredService<IMeetingRepository>();
            var meetingIds = (await repository.ListDeletingAsync(cancellationToken)).Select(meeting => meeting.ID).ToArray();
            bool complete = true;
            foreach (var meetingId in meetingIds) complete &= await RecoverMeetingAsync(meetingId, cancellationToken);
            return complete;

        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            logger.LogError(exception, "Meeting deletion recovery scan failed. ExceptionType: {ExceptionType}", exception.GetType().Name);
            return false;
        }
    }

    private async Task<bool> RecoverMeetingAsync(Guid meetingId, CancellationToken cancellationToken)
    {
        try
        {
            var deletedAt = timeProvider.GetUtcNow();
            agentConnections.TerminateMeeting(meetingId);
            await using var scope = scopeFactory.CreateAsyncScope();
            var meetings = scope.ServiceProvider.GetRequiredService<IMeetingRepository>();
            var participants = scope.ServiceProvider.GetRequiredService<IMeetingParticipantRepository>();
            var lifecycle = scope.ServiceProvider.GetRequiredService<IMeetingLifecycleRepository>();
            var agents = scope.ServiceProvider.GetRequiredService<IAgentCollaborationCleanupService>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var runner = scope.ServiceProvider.GetRequiredService<IMeetingTransactionService>();
            foreach (var resources in scope.ServiceProvider.GetServices<IMeetingDeletionResourceCleanup>())
                await resources.DeleteForMeetingAsync(meetingId, cancellationToken);
            var removed = await runner.RunAsync(async token =>
            {
                var meeting = await meetings.FindByIdAsync(meetingId, token);
                if (meeting is null) return null;
                if (meeting.LifecycleState != Domain.Enums.MeetingLifecycleState.Deleting)
                    throw new InvalidOperationException("Deletion recovery requires a Deleting meeting.");
                var deletion = await lifecycle.FindDeletionAsync(meetingId, token);
                if (deletion is not null) unitOfWork.RegisterDelete(deletion);
                await agents.DeleteForMeetingAsync(meetingId, deletedAt, token);
                await scope.ServiceProvider.GetRequiredService<IMeetingCleanupRepository>().DeleteRoomAccessAsync(meetingId, token);
                foreach (var leave in await lifecycle.ListLeavesAsync(meetingId, token)) unitOfWork.RegisterDelete(leave);
                var roster = await participants.ListAsync(meetingId, token);
                foreach (var participant in roster) unitOfWork.RegisterDelete(participant);
                var receipt = await meetings.FindActiveReceiptByMeetingIdAsync(meetingId, token);
                if (receipt is not null) unitOfWork.RegisterDelete(receipt);
                scope.ServiceProvider.GetRequiredService<IRoomChangeWriter>().Deleted(meetingId);
                unitOfWork.RegisterDelete(meeting);
                return new MeetingRemoved(meetingId, roster.Where(p => p.UserId.HasValue && !p.HiddenFromHistory)
                    .Select(p => p.UserId!.Value).ToHashSet());
            }, cancellationToken);
            if (removed is not null) scope.ServiceProvider.GetRequiredService<IEventBus>().Publish(removed);
            realtimeTermination.TerminateMeeting(meetingId);
            realtimeGate.Forget(meetingId);
            return true;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Meeting deletion recovery failed for {MeetingId}. ExceptionType: {ExceptionType}", meetingId, exception.GetType().Name);
            return false;
        }
    }

}
