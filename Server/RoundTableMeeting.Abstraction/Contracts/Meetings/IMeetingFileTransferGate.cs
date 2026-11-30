namespace RoundTableMeeting.Abstraction.Services;

/// <summary>跟踪各会议正在进行的文件传输，在会议关闭时取消并等候传输结束。</summary>
public interface IMeetingFileTransferGate
{
    /// <summary>开始跟踪指定会议的一次文件传输。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <returns>传输租约；会议关闭或正在排空传输时为 null。</returns>
    IMeetingFileTransferLease? Acquire(Guid meetingId);
    /// <summary>取消该会议的文件传输并等待在途传输结束。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    Task CancelAndDrainAsync(Guid meetingId, CancellationToken ct = default);
}
