namespace RoundTableMeeting.Domain.Enums;

/// <summary>Agent回复任务状态的取值。</summary>
public enum AgentReplyTaskState
{
	/// <summary>已排队等待处理。</summary>
	Queued,
	/// <summary>已投递。</summary>
	Delivered,
	/// <summary>正在处理。</summary>
	Processing,
	/// <summary>已回复。</summary>
	Replied,
	/// <summary>操作失败。</summary>
	Failed,
	/// <summary>操作已取消。</summary>
	Cancelled
}
