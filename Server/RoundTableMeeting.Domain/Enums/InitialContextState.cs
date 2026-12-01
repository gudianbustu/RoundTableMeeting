namespace RoundTableMeeting.Domain.Enums;

/// <summary>初始上下文状态的取值。</summary>
public enum InitialContextState
{
	/// <summary>已准备，等待投递。</summary>
	Prepared,
	/// <summary>已确认接收。</summary>
	Confirmed
}
