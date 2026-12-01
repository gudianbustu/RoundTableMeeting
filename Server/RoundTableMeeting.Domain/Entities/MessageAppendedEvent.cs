namespace RoundTableMeeting.Domain.Entities;

/// <summary>消息追加成功后持久化的事件。</summary>
public sealed class MessageAppendedEvent : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>消息标识。</summary>
    public Guid MessageId { get; private set; }
    /// <summary>序号。</summary>
    public long Sequence { get; private set; }
    /// <summary>事件发生时间（UTC）。</summary>
    public DateTimeOffset OccurredAtUtc { get; private set; }
    /// <summary>初始化消息追加成功后持久化的事件。</summary>
    public MessageAppendedEvent() { }
    private MessageAppendedEvent(Guid meetingId, Guid messageId, long sequence, DateTimeOffset occurredAtUtc)
    {
        if (meetingId == Guid.Empty) throw new ArgumentException("Meeting is required.", nameof(meetingId));
        if (messageId == Guid.Empty) throw new ArgumentException("Message is required.", nameof(messageId));
        if (sequence is < 1 or > 9_007_199_254_740_991) throw new ArgumentOutOfRangeException(nameof(sequence));
        MeetingId = meetingId; MessageId = messageId; Sequence = sequence; OccurredAtUtc = occurredAtUtc;
    }
    /// <summary>创建记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="messageId">消息标识。</param>
    /// <param name="sequence">序号。</param>
    /// <param name="occurredAtUtc">事件发生时间（UTC）。</param>
    /// <returns>消息追加成功后持久化的事件。</returns>
    public static MessageAppendedEvent Create(Guid meetingId, Guid messageId, long sequence, DateTimeOffset occurredAtUtc)
        => new(meetingId, messageId, sequence, occurredAtUtc);
}
