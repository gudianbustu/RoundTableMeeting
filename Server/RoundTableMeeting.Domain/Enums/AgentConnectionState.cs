namespace RoundTableMeeting.Domain.Enums;

/// <summary>Agent连接状态的取值。</summary>
public enum AgentConnectionState
{
	/// <summary>连接已建立。</summary>
	Connected,
	/// <summary>连接已断开。</summary>
	Disconnected,
    /// <summary>已保留身份，连接尚在激活。</summary>
    Activating,
    /// <summary>连接已被新连接接管。</summary>
    Superseded
}
