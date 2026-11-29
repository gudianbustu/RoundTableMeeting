namespace RoundTableMeeting.Abstraction.Services;

/// <summary>表示一次在途文件传输；释放租约表示该次传输结束。</summary>
public interface IMeetingFileTransferLease : IDisposable
{
    /// <summary>取消当前操作的令牌。</summary>
    CancellationToken CancellationToken { get; }
}
