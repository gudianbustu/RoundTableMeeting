namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>按参会身份和代次领取会话指引，处理后确认领取的具体投递。</summary>
public interface ISessionEventSubscriptions
{
    /// <summary>读取按序待办并结束已撤销的可选讨论，不推进已领取指引的完成状态。</summary>
    /// <param name="binding">当前会话绑定。</param>
    /// <param name="ct">取消信号。</param>
    /// <returns>本批可处理的会话指引及继续读取的提示。</returns>
    Task<PendingSessionEvents> ReadAsync(SessionEventBinding binding, CancellationToken ct);

    /// <summary>幂等完成本身份本代次已处理的单条指引或合并批次。</summary>
    /// <param name="binding">当前会话绑定。</param>
    /// <param name="eventIds">实际处理的投递标识。</param>
    /// <param name="ct">取消信号。</param>
    Task CompleteAsync(SessionEventBinding binding, IReadOnlyCollection<Guid> eventIds, CancellationToken ct);
}
