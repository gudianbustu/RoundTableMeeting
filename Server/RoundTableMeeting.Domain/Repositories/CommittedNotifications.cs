namespace RoundTableMeeting.Domain.Repositories;

/// <summary>将事务提交后的变化送到当前宿主的等待者。</summary>
public sealed class CommittedNotifications
{
    /// <summary>账号有新的可投递事件。</summary>
    public event Action<Guid>? AccountChanged;
    /// <summary>指定参会者需要重新核对收件箱或资格。</summary>
    public event Action<Guid>? MemberChanged;
    /// <summary>连接或活动的到期时间发生变化。</summary>
    public ChangeSignal Recovery { get; } = new();
    /// <summary>通知账号订阅者。</summary>
    /// <param name="id">账号标识。</param>
    public void Account(Guid id) => AccountChanged?.Invoke(id);
    /// <summary>通知参会者的收件箱订阅者。</summary>
    /// <param name="id">成员标识。</param>
    public void Member(Guid id) => MemberChanged?.Invoke(id);
}
