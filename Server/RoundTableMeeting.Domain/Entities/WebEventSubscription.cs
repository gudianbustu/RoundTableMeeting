namespace RoundTableMeeting.Domain.Entities;

/// <summary>一个网页订阅的当前传输代次和连续确认位置。</summary>
public sealed class WebEventSubscription
{
    /// <summary>所属会议。</summary>
    public Guid MeetingId { get; init; }
    /// <summary>身份来自宿主认证。</summary>
    public Guid ReceiverId { get; init; }
    /// <summary>页面订阅标识，重连时复用。</summary>
    public Guid SubscriptionId { get; init; }
    /// <summary>正式重新入会后改变的成员代次。</summary>
    public long MembershipRevision { get; set; }
    /// <summary>当前连接代次。</summary>
    public string ConnectionId { get; set; } = "";
    /// <summary>此前已应用或由首次授权快照覆盖的位置。</summary>
    public long AppliedThrough { get; set; }
    /// <summary>本次登记时由在线与活动快照覆盖的最后位置。</summary>
    public long StateSnapshotThrough { get; set; }
    /// <summary>当前连接已经领取、等待网页确认的内部位置。</summary>
    public long? OfferedPosition { get; set; }
}
