using RoundTableMeeting.Domain.AgentCollaboration;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

/// <summary>Agent上报的失败处理决定。</summary>
/// <param name="RetryCycle">重试周期。</param>
/// <param name="RetryExhausted">是否已耗尽重试次数。</param>
/// <param name="StopReason">停止原因。</param>
/// <param name="NextRetryAtUtc">下一次重试时间（UTC）。</param>
public sealed record AgentReportedFailureDecision(int RetryCycle, bool RetryExhausted, AgentTaskStopReason? StopReason, DateTimeOffset? NextRetryAtUtc);
