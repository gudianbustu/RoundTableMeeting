namespace RoundTableMeeting.Abstraction.Services;

/// <summary>Request-scoped identity set only by a validated Agent transport adapter. 当前会议操作所绑定的 Agent 身份。</summary>
public sealed class MeetingAgentContext
{
    private (Guid MeetingId, Guid ParticipantId)? actor;
    /// <summary>确定当前连接对应的参会者。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <returns>标识；没有匹配结果时为 null。</returns>
    public Guid? ParticipantFor(Guid meetingId) => actor is { } value && value.MeetingId == meetingId ? value.ParticipantId : null;
    /// <summary>将已验证的 Agent 身份绑定到当前请求。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <returns>释放后清除本次身份绑定的作用域。</returns>
    public IDisposable Enter(Guid meetingId, Guid participantId)
    {
        if (actor is not null) throw new InvalidOperationException("An Agent identity is already bound.");
        actor = (meetingId, participantId);
        return new Scope(() => actor = null);
    }
    // The adapter holds the shared gate before entering this identity. Re-entering a
    // writer-preferring gate could deadlock while a membership mutation waits.
    /// <summary>为本次会议读写申请共享租约。</summary>
    /// <param name="gate">并发访问控制。</param>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>会议实时共享租约；没有匹配结果时为 null。</returns>
    public ValueTask<IMeetingRealtimeSharedLease?> AcquireSharedAsync(IMeetingRealtimeGate gate, Guid meetingId, CancellationToken ct)
        => ParticipantFor(meetingId) is not null ? ValueTask.FromResult<IMeetingRealtimeSharedLease?>(new BorrowedLease()) : gate.AcquireSharedAsync(meetingId, ct);
    private sealed class BorrowedLease : IMeetingRealtimeSharedLease { public void Dispose() { } }
    private sealed class Scope(Action dispose) : IDisposable { public void Dispose() => dispose(); }
}
