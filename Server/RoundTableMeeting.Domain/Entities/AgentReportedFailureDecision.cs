using RoundTableMeeting.Domain.AgentCollaboration;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

public sealed record AgentReportedFailureDecision(int RetryCycle, bool RetryExhausted, AgentTaskStopReason? StopReason, DateTimeOffset? NextRetryAtUtc);
