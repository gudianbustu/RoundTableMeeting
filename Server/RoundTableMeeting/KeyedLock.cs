namespace RoundTableMeeting;

/// <summary>在同一业务键内串行执行，最后一位使用者退出时释放锁。</summary>
/// <typeparam name="TKey">业务键类型。</typeparam>
internal sealed class KeyedLock<TKey> where TKey : notnull
{
    private readonly Dictionary<TKey, Entry> locks = new();
    private readonly object sync = new();

    internal async ValueTask<IAsyncDisposable> AcquireAsync(TKey key, CancellationToken cancellationToken)
    {
        Entry entry;
        lock (sync)
        {
            if (!locks.TryGetValue(key, out entry!))
            {
                entry = new Entry();
                locks.Add(key, entry);
            }
            entry.Users++;
        }

        try
        {
            await entry.Gate.WaitAsync(cancellationToken);
            return new Lease(this, key, entry);
        }
        catch
        {
            Release(key, entry, releaseGate: false);
            throw;
        }
    }

    private void Release(TKey key, Entry entry, bool releaseGate)
    {
        if (releaseGate) entry.Gate.Release();
        lock (sync)
        {
            entry.Users--;
            if (entry.Users == 0
                && locks.TryGetValue(key, out var current)
                && ReferenceEquals(current, entry))
            {
                locks.Remove(key);
                entry.Gate.Dispose();
            }
        }
    }

    private sealed class Entry
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public int Users { get; set; }
    }

    private sealed class Lease(KeyedLock<TKey> coordinator, TKey key, Entry entry) : IAsyncDisposable
    {
        private KeyedLock<TKey>? owner = coordinator;

        public ValueTask DisposeAsync()
        {
            var current = Interlocked.Exchange(ref owner, null);
            if (current is null) return ValueTask.CompletedTask;
            current.Release(key, entry, releaseGate: true);
            return ValueTask.CompletedTask;
        }
    }
}
