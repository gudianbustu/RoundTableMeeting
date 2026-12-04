namespace RoundTableMeeting.Domain.Entities;

/// <summary>单个网页实例对账号通知的确认进度。</summary>
public sealed class AccountPageSubscription
{
    /// <summary>认证账号。</summary>
    public Guid UserId { get; init; }
    /// <summary>网页实例标识。</summary>
    public Guid SubscriptionId { get; init; }
    /// <summary>当前连接代次。</summary>
    public string ConnectionId { get; set; } = "";
    /// <summary>此页已经处理的账号通知位置。</summary>
    public long AppliedThrough { get; set; }
    /// <summary>最近一次恢复时已经存在的通知上界，补投不弹窗。</summary>
    public long RecoveryThrough { get; set; }
    /// <summary>已经向本页提出、尚未确认的单项投递。</summary>
    public long? OfferedPosition { get; set; }
}
