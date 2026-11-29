namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述Agent活动状态的数据。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="State">状态。</param>
/// <param name="ActiveTaskId">处于活动状态任务标识。</param>
/// <param name="FailureCode">失败代码。</param>
/// <param name="ChangedAt">状态最近变化的时间。</param>
public sealed record AgentActivityDto(Guid MeetingId, Guid ParticipantId, string State, Guid? ActiveTaskId, string? FailureCode, DateTimeOffset ChangedAt)
{
    /// <summary>修订号。</summary>
    public long Revision { get; init; }
    /// <summary>原因。</summary>
    public string? Reason { get; init; }
    /// <summary>是否已耗尽重试次数。</summary>
    public bool? RetryExhausted { get; init; }
    /// <summary>下一次重试时间。</summary>
    public DateTimeOffset? NextRetryAt { get; init; }
    /// <summary>连接处理方式。</summary>
    public string? ConnectionDisposition { get; init; }
}
