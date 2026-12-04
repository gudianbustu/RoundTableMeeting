namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>认证账号、独立页面及本次服务端连接的绑定。</summary>
/// <param name="UserId">认证主体。</param>
/// <param name="SubscriptionId">页面随机标识。</param>
/// <param name="ConnectionId">本次传输代次。</param>
public sealed record AccountPageBinding(Guid UserId, Guid SubscriptionId, string ConnectionId);
