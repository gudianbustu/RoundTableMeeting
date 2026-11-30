namespace RoundTableMeeting.Abstraction.Services;

/// <summary>根据请求来源、会议、显示名和传输会话限制 Agent 加入频率。</summary>
public interface IAgentJoinRateLimiter
{
	/// <summary>检查限流窗口并尝试取得操作配额。</summary>
	/// <param name="sourceAddress">用于限流的调用方地址。</param>
	/// <param name="meetingCode">入会码。</param>
	/// <param name="displayName">显示名。</param>
	/// <param name="transportSession">请求所绑定的 MCP 传输会话。</param>
	/// <param name="retryAfterSeconds">被限流时建议等待的秒数。</param>
	/// <returns>请求获准时为 true；超限时为 false。</returns>
	bool TryAcquire(string? sourceAddress, string? meetingCode, string? displayName, McpTransportSessionKey transportSession, out int retryAfterSeconds);
}
