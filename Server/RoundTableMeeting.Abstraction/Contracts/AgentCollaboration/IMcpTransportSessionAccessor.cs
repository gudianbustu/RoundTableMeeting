namespace RoundTableMeeting.Abstraction.Services;

/// <summary>获取当前请求所属的 MCP 传输会话键。</summary>
public interface IMcpTransportSessionAccessor
{
	/// <summary>当前。</summary>
	McpTransportSessionKey? Current { get; }
}
