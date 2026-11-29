using RoundTableMeeting.Domain.AgentCollaboration;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

public sealed partial class AgentTaskDeliveryAttempt
{
    public long ConnectionGeneration { get; private set; } = 1;
    public long BindingVersion { get; private set; } = 1;
    public int RetryCycle { get; private set; }
    public string ContextFormatVersion { get; private set; } = "agent-context-v1";
    public DateTimeOffset? ConfirmedAtUtc { get; private set; }
    public DateTimeOffset? ConfirmationDeadlineUtc { get; private set; }
    public DateTimeOffset? InvalidatedAtUtc { get; private set; }
    public string? InvalidationReason { get; private set; }
    public Guid? ReplacementAttemptId { get; private set; }
    public string? ReportedFailureCode { get; private set; }
    public AgentReportedFailureDecision? FailureDecision { get; private set; }
}
