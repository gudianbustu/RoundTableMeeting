using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

/// <summary>消息事件向指定消费者投递的状态。</summary>
public sealed class MessageEventDelivery : BaseEntity
{
    /// <summary>事件标识。</summary>
    public Guid EventId { get; private set; }
    /// <summary>消费者名称。</summary>
    public string ConsumerName { get; private set; } = string.Empty;
    /// <summary>状态。</summary>
    public MessageEventDeliveryState State { get; private set; }
    /// <summary>尝试数量。</summary>
    public int AttemptCount { get; private set; }
    /// <summary>可开始处理的时间（UTC）。</summary>
    public DateTimeOffset AvailableAtUtc { get; private set; }
    /// <summary>租约标识。</summary>
    public Guid? LeaseId { get; private set; }
    /// <summary>租约到期时间（UTC）。</summary>
    public DateTimeOffset? LeaseExpiresAtUtc { get; private set; }
    /// <summary>完成时间（UTC）。</summary>
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    /// <summary>初始化消息事件向指定消费者投递的状态。</summary>
    public MessageEventDelivery() { }
    private MessageEventDelivery(Guid eventId, string consumerName, DateTimeOffset availableAtUtc)
    {
        if (eventId == Guid.Empty) throw new ArgumentException("Event is required.", nameof(eventId));
        if (string.IsNullOrWhiteSpace(consumerName)) throw new ArgumentException("Consumer is required.", nameof(consumerName));
        EventId = eventId; ConsumerName = consumerName; AvailableAtUtc = availableAtUtc; State = MessageEventDeliveryState.Pending;
    }
    /// <summary>创建记录。</summary>
    /// <param name="eventId">事件标识。</param>
    /// <param name="consumerName">消费者名称。</param>
    /// <param name="availableAtUtc">可开始处理的时间（UTC）。</param>
    /// <returns>消息事件向指定消费者投递的状态。</returns>
    public static MessageEventDelivery Create(Guid eventId, string consumerName, DateTimeOffset availableAtUtc) => new(eventId, consumerName, availableAtUtc);
    /// <summary>为本次处理取得投递租约。</summary>
    /// <param name="leaseId">租约标识。</param>
    /// <param name="expiresAtUtc">到期时间（UTC）。</param>
    public void Lease(Guid leaseId, DateTimeOffset expiresAtUtc)
    {
        if (leaseId == Guid.Empty) throw new ArgumentException("Lease is required.", nameof(leaseId));
        if (expiresAtUtc <= AvailableAtUtc) throw new ArgumentOutOfRangeException(nameof(expiresAtUtc));
        if (State is not MessageEventDeliveryState.Pending and not MessageEventDeliveryState.Leased) throw new InvalidOperationException("Delivery is not available.");
        State = MessageEventDeliveryState.Leased; LeaseId = leaseId; LeaseExpiresAtUtc = expiresAtUtc;
    }
    /// <summary>将投递标记为完成。</summary>
    /// <param name="leaseId">租约标识。</param>
    /// <param name="completedAtUtc">完成时间（UTC）。</param>
    /// <returns>成功完成将投递标记为完成时为 true。</returns>
    public bool Complete(Guid leaseId, DateTimeOffset completedAtUtc)
    {
        if (State != MessageEventDeliveryState.Leased || LeaseId != leaseId) return false;
        State = MessageEventDeliveryState.Completed; CompletedAtUtc = completedAtUtc; LeaseId = null; LeaseExpiresAtUtc = null; return true;
    }
    /// <summary>记录本次失败并更新后续处理状态。</summary>
    /// <param name="leaseId">租约标识。</param>
    /// <param name="availableAtUtc">可开始处理的时间（UTC）。</param>
    /// <param name="suspend">是否暂停后续投递。</param>
    /// <returns>成功完成记录本次失败并更新后续处理状态时为 true。</returns>
    public bool Fail(Guid leaseId, DateTimeOffset availableAtUtc, bool suspend)
    {
        if (State != MessageEventDeliveryState.Leased || LeaseId != leaseId) return false;
        AttemptCount++; State = suspend ? MessageEventDeliveryState.Suspended : MessageEventDeliveryState.Pending; AvailableAtUtc = availableAtUtc; LeaseId = null; LeaseExpiresAtUtc = null; return true;
    }
    /// <summary>恢复处理已挂起的事件投递。</summary>
    /// <param name="availableAtUtc">可开始处理的时间（UTC）。</param>
    public void Resume(DateTimeOffset availableAtUtc)
    {
        if (State != MessageEventDeliveryState.Suspended) throw new InvalidOperationException("Delivery is not suspended.");
        State = MessageEventDeliveryState.Pending; AvailableAtUtc = availableAtUtc; CompletedAtUtc = null; LeaseId = null; LeaseExpiresAtUtc = null;
    }
}
