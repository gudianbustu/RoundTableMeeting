namespace RoundTableMeeting.Abstraction.Services;

/// <summary>在会议删除期间清理关联的 Agent 协作数据。</summary>
public interface IAgentCollaborationCleanupService
{
    /// <summary>清理与指定会议关联的数据。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="cancelledAtUtc">操作取消的时间（UTC）。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    Task DeleteForMeetingAsync(Guid meetingId, DateTimeOffset cancelledAtUtc, CancellationToken cancellationToken = default);
}
