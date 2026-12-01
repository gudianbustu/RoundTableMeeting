using RoundTableMeeting.Domain.AgentCollaboration;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

public sealed partial class AgentReplyTask
{
    /// <summary>当前投递尝试的标识。</summary>
    public Guid? CurrentAttemptId { get; private set; }
    /// <summary>重试周期。</summary>
    public int RetryCycle { get; private set; }
    /// <summary>自动重试数量。</summary>
    public int AutomaticRetryCount { get; private set; }
    /// <summary>下一次重试时间（UTC）。</summary>
    public DateTimeOffset? NextRetryAtUtc { get; private set; }
    /// <summary>是否已耗尽重试次数。</summary>
    public bool RetryExhausted { get; private set; }
    /// <summary>停止原因。</summary>
    public AgentTaskStopReason? StopReason { get; private set; }
}
