using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>协调会议的并发读写、独占状态变更和关闭操作。</summary>
public interface IMeetingRealtimeGate
{
    /// <summary>为会议操作取得共享访问权。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>共享租约；会议拒绝新访问时为 null。</returns>
    ValueTask<IMeetingRealtimeSharedLease?> AcquireSharedAsync(Guid meetingId, CancellationToken cancellationToken = default);
    /// <summary>阻止新读者进入，等待已有共享访问结束后独占会议。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="timeout">超时。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>关闭租约；会议已关闭或等待超时时为 null。</returns>
    ValueTask<IMeetingRealtimeExclusiveLease?> AcquireExclusiveCloseAsync(Guid meetingId, TimeSpan timeout, CancellationToken cancellationToken = default);
    /// <summary>等待当前读者退出，并独占会议以更改成员等状态。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="timeout">超时。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>变更租约；会议已关闭或等待超时时为 null。</returns>
    ValueTask<IMeetingRealtimeExclusiveLease?> AcquireExclusiveMutationAsync(Guid meetingId, TimeSpan timeout, CancellationToken cancellationToken = default);
    /// <summary>移除会议的并发控制记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    void Forget(Guid meetingId);
}
