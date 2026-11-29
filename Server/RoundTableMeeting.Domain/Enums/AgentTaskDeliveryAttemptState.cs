namespace RoundTableMeeting.Domain.Enums;

/// <summary>一次 Agent 任务投递的持久化记录状态的取值。</summary>
public enum AgentTaskDeliveryAttemptState
{
	/// <summary>已准备，等待投递。</summary>
	Prepared,
	/// <summary>已投递。</summary>
	Delivered,
	/// <summary>已放弃本次尝试。</summary>
	Abandoned,
    /// <summary>已确认接收。</summary>
    Confirmed
}
