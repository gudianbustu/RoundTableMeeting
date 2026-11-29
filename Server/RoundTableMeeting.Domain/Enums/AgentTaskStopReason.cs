namespace RoundTableMeeting.Domain.Enums;

/// <summary>Agent任务停止原因的取值。</summary>
public enum AgentTaskStopReason
{
    /// <summary>可用的尝试次数已耗尽。</summary>
    AttemptsExhausted,
    /// <summary>失败后不能自动重试。</summary>
    PermanentFailure
}
