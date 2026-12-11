namespace RoundTableMeeting.Domain.Repositories;

/// <summary>保存当前变更的等待任务。先取得任务再读快照，可以合并通知且不会漏掉并发写入。</summary>
public sealed class ChangeSignal
{
    private TaskCompletionSource next = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>取得下一次变化的等待任务。</summary>
    public Task Next => Volatile.Read(ref next).Task;

    /// <summary>等待状态变化或最近一次到期；没有截止时间时一直等待。</summary>
    /// <param name="change">读取快照前取得的变化任务。</param>
    /// <param name="deadline">下次到期时间。</param>
    /// <param name="clock">业务时钟。</param>
    /// <param name="ct">终止等待。</param>
    public static async Task WaitUntilAsync(Task change, DateTimeOffset? deadline, TimeProvider clock, CancellationToken ct)
    {
        if (!deadline.HasValue) { await change.WaitAsync(ct); return; }
        var delay = deadline.Value - clock.GetUtcNow();
        if (delay <= TimeSpan.Zero) return;
        try { await change.WaitAsync(delay, clock, ct); }
        catch (TimeoutException) { }
    }

    /// <summary>唤醒当前所有等待者。</summary>
    public void Notify() => Interlocked.Exchange(ref next, new(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
}
