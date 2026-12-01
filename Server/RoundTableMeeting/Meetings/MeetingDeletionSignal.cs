using System.Threading.Channels;
using RoundTableMeeting.Abstraction.Services;

namespace RoundTableMeeting.Meetings;

/// <inheritdoc/>
public sealed class MeetingDeletionSignal : IMeetingDeletionSignal
{
    private readonly Channel<bool> channel = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        FullMode = BoundedChannelFullMode.DropWrite,
        SingleReader = true,
        SingleWriter = false
    });

    /// <inheritdoc/>
    public void Notify() => channel.Writer.TryWrite(true);

    /// <summary>等待当前会议中可见的消息或状态变化。</summary>
    /// <param name="maximumDelay">最大延迟。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    public async Task WaitAsync(TimeSpan maximumDelay, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(maximumDelay);
        try { await channel.Reader.ReadAsync(timeout.Token); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
    }
}
