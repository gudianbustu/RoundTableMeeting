namespace RoundTableMeeting.Abstraction.Services;

// Runs before the database purge, outside its write transaction. Implementations must be idempotent.
// Batch 2 registers the managed attachment-store implementation here.
/// <summary>清理由指定会议占用的外部资源。</summary>
public interface IMeetingDeletionResourceCleanup
{
    /// <summary>清理与指定会议关联的数据。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    Task DeleteForMeetingAsync(Guid meetingId, CancellationToken cancellationToken = default);
}
