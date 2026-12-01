namespace RoundTableMeeting.Domain.Enums;

/// <summary>Agent恢复操作类别的取值。</summary>
public enum AgentRecoveryOperationKind
{
    /// <summary>加入。</summary>
    Join,
    /// <summary>恢复。</summary>
    Resume,
    /// <summary>重试。</summary>
    Retry
}
