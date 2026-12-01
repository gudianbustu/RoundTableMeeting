using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Repositories;

/// <summary>在删会事务内清理会议关联的持久化数据。</summary>
public interface IMeetingCleanupRepository
{
    /// <summary>在当前删除事务内读取会议状态；缺少事务时拒绝操作。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>数据库中的会议状态，会议不存在时为空。</returns>
    Task<MeetingLifecycleState?> ReadStateForCleanupAsync(Guid meetingId, CancellationToken ct);

    /// <summary>读取需要在清理前取消的未完成任务。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>本会议中尚未回复或取消的任务。</returns>
    Task<IReadOnlyList<AgentReplyTask>> ListUnfinishedTasksAsync(Guid meetingId, CancellationToken ct);

    /// <summary>保存任务取消状态，再解除关联并清除该会议的 Agent 协作记录。</summary>
    /// <param name="meetingId">正在删除的会议标识。</param>
    /// <param name="cancelledTasks">本次已取消、需要先持久化的任务。</param>
    /// <param name="ct">取消令牌。</param>
    Task PurgeAgentDataAsync(Guid meetingId, IReadOnlyList<AgentReplyTask> cancelledTasks, CancellationToken ct);

    /// <summary>批量清除指定会议的消息、附件记录和消息投递等关联数据。</summary>
    /// <param name="meetingId">正在删除的会议标识。</param>
    /// <param name="ct">取消令牌。</param>
    Task PurgeMessagesAsync(Guid meetingId, CancellationToken ct);
}
