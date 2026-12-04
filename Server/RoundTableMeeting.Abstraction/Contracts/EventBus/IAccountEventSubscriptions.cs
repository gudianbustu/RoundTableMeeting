namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>账号通知按页面独立登记、领取与确认。</summary>
public interface IAccountEventSubscriptions
{
    /// <summary>新页面从快照开始，原页面恢复时保留原进度。</summary>
    /// <param name="binding">已认证的网页连接。</param>
    /// <param name="previousConnectionId">尝试接管的原代次。</param>
    /// <param name="ct">取消信号。</param>
    /// <returns>登记或接管是否成功。</returns>
    Task<bool> RegisterAsync(AccountPageBinding binding, string? previousConnectionId, CancellationToken ct);
    /// <summary>复核当前授权后提出单项投递。</summary>
    /// <param name="binding">当前网页连接。</param>
    /// <param name="ct">取消信号。</param>
    /// <returns>网页可以应用的下一项通知。</returns>
    Task<AccountNotice?> NextAsync(AccountPageBinding binding, CancellationToken ct);
    /// <summary>发送前复核已领取项的授权和当前连接，不影响其他项的首投状态。</summary>
    /// <param name="binding">当前网页。</param>
    /// <param name="eventId">将向该连接发送的通知。</param>
    /// <param name="ct">取消信号。</param>
    /// <returns>该连接仍可接收时为真。</returns>
    Task<bool> CanSendAsync(AccountPageBinding binding, Guid eventId, CancellationToken ct);
    /// <summary>只推进当前页已经领取的投递。</summary>
    /// <param name="binding">当前网页连接。</param>
    /// <param name="eventId">实际处理的投递标识。</param>
    /// <param name="ct">取消信号。</param>
    /// <returns>是否已确认。</returns>
    Task<bool> AcknowledgeAsync(AccountPageBinding binding, Guid eventId, CancellationToken ct);
}
