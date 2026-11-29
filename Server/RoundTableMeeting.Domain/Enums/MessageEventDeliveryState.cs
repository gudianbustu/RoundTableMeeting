namespace RoundTableMeeting.Domain.Enums;

/// <summary>消息事件向指定消费者投递的状态状态的取值。</summary>
public enum MessageEventDeliveryState {
    /// <summary>等待处理。</summary>
    Pending,
    /// <summary>已被消费者取得处理租约。</summary>
    Leased,
    /// <summary>操作已完成。</summary>
    Completed,
    /// <summary>已暂停处理，等待显式恢复。</summary>
    Suspended }
