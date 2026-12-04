namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>处理网页订阅恢复、按身份领取出站事件与送达确认。</summary>
public interface IWebEventSubscriptions
{
    /// <summary>在断开离场连接前，读取该页面原成员代次的终止指令。</summary>
    /// <param name="binding">即将关闭的网页连接。</param>
    /// <param name="factId">已经提交的离场事实。</param>
    /// <param name="ct">取消信号。</param>
    /// <returns>只包含关闭指令的投递；连接或代次不匹配时为空。</returns>
    Task<WebEventReference?> ClosureAsync(WebEventBinding binding, Guid factId, CancellationToken ct);

    /// <summary>在当前参会资格下登记网页。首次以快照为起点；重连保留已确认位置。</summary>
    /// <param name="binding">认证后的订阅绑定。</param>
    /// <param name="previousConnectionId">恢复时页面此前使用的连接代次。</param>
    /// <param name="ct">取消信号。</param>
    /// <returns>是否具有订阅资格。</returns>
    Task<bool> RegisterAsync(WebEventBinding binding, string? previousConnectionId, CancellationToken ct);

    /// <summary>按顺序读取最早未确认项，重复读取返回同一项。</summary>
    /// <param name="binding">当前连接绑定。</param>
    /// <param name="ct">取消信号。</param>
    /// <returns>授权事件；没有待办或绑定失效时为空。</returns>
    Task<WebEventReference?> NextAsync(WebEventBinding binding, CancellationToken ct);

    /// <summary>确认该连接当前待办，重复确认幂等，失效连接不能推进位置。</summary>
    /// <param name="binding">当前连接绑定。</param>
    /// <param name="eventId">已经处理的出站事件。</param>
    /// <param name="ct">取消信号。</param>
    /// <returns>确认是否有效。</returns>
    Task<bool> AcknowledgeAsync(WebEventBinding binding, Guid eventId, CancellationToken ct);
}
