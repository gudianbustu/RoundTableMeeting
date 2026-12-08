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

    /// <summary>清除房间关联的连接、游标和恢复操作。</summary>
    /// <param name="meetingId">房间标识。</param>
    /// <param name="ct">取消令牌。</param>
    Task PurgeAgentDataAsync(Guid meetingId, CancellationToken ct);

    /// <summary>清除房间的访问凭证和账号投递记录。</summary>
    /// <param name="meetingId">正在删除的会议标识。</param>
    /// <param name="ct">取消令牌。</param>
    Task DeleteRoomAccessAsync(Guid meetingId, CancellationToken ct);
}
