using RoundTableMeeting.Domain.AgentCollaboration;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

public sealed partial class AgentReplyTask
{
    public Guid? CurrentAttemptId { get; private set; }
    public int RetryCycle { get; private set; }
    public int AutomaticRetryCount { get; private set; }
    public DateTimeOffset? NextRetryAtUtc { get; private set; }
    public bool RetryExhausted { get; private set; }
    public AgentTaskStopReason? StopReason { get; private set; }
}
