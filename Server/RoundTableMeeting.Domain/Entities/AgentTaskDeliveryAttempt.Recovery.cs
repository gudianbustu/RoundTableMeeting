using RoundTableMeeting.Domain.AgentCollaboration;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

public sealed partial class AgentTaskDeliveryAttempt
{
    /// <summary>用于区分新旧连接的代次。</summary>
    public long ConnectionGeneration { get; private set; } = 1;
    /// <summary>用于识别失效绑定的版本号。</summary>
    public long BindingVersion { get; private set; } = 1;
    /// <summary>重试周期。</summary>
    public int RetryCycle { get; private set; }
    /// <summary>上下文格式版本。</summary>
    public string ContextFormatVersion { get; private set; } = "agent-context-v1";
    /// <summary>确认时间（UTC）。</summary>
    public DateTimeOffset? ConfirmedAtUtc { get; private set; }
    /// <summary>确认截止时间UTC。</summary>
    public DateTimeOffset? ConfirmationDeadlineUtc { get; private set; }
    /// <summary>标记失效的时间（UTC）。</summary>
    public DateTimeOffset? InvalidatedAtUtc { get; private set; }
    /// <summary>失效原因。</summary>
    public string? InvalidationReason { get; private set; }
    /// <summary>替代尝试标识。</summary>
    public Guid? ReplacementAttemptId { get; private set; }
    /// <summary>上报的失败代码。</summary>
    public string? ReportedFailureCode { get; private set; }
    /// <summary>失败处理决定。</summary>
    public AgentReportedFailureDecision? FailureDecision { get; private set; }
}
