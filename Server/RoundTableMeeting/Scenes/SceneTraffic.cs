namespace RoundTableMeeting.Scenes;

/// <summary>运行时切换期间暂停进入场景的调用，已有调用和发件箱交接全部退出后才释放旧实例。</summary>
internal sealed class SceneTraffic
{
    private readonly Lock sync = new();
    private int readers;
    private TaskCompletionSource? drained;
    private TaskCompletionSource? resume;

    internal IDisposable? TryEnter()
    {
        lock (sync)
        {
            if (resume != null) return null;
            readers++;
            return new Lease(ReleaseReader);
        }
    }

    internal async ValueTask<IDisposable> EnterAsync(CancellationToken ct)
    {
        while (true)
        {
            Task wait;
            lock (sync)
            {
                if (TryEnter() is { } lease) return lease;
                wait = resume!.Task;
            }
            await wait.WaitAsync(ct);
        }
    }

    // 写入者由站点市场串行调度。取消等待也要唤醒被挡住的新请求。
    internal async Task<IDisposable> PauseAsync(CancellationToken ct)
    {
        Task wait;
        lock (sync)
        {
            if (resume != null) throw new InvalidOperationException("已有场景切换正在执行。");
            resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
            drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
            wait = readers == 0 ? Task.CompletedTask : drained.Task;
        }
        try { await wait.WaitAsync(ct); }
        catch { Resume(); throw; }
        return new Lease(Resume);
    }

    private void ReleaseReader()
    {
        lock (sync) if (--readers == 0) drained?.TrySetResult();
    }

    private void Resume()
    {
        lock (sync)
        {
            drained = null;
            resume!.TrySetResult();
            resume = null;
        }
    }

    private sealed class Lease(Action release) : IDisposable
    {
        private Action? action = release;
        public void Dispose() => Interlocked.Exchange(ref action, null)?.Invoke();
    }
}
