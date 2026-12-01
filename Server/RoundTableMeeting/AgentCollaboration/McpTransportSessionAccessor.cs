using System.Security.Cryptography;
using System.Text;
using ModelContextProtocol.Server;
using RoundTableMeeting.Abstraction.Services;

namespace RoundTableMeeting.AgentCollaboration;

/// <inheritdoc/>
public sealed class McpTransportSessionAccessor : IMcpTransportSessionAccessor
{
	/// <inheritdoc/>
	public McpTransportSessionKey? Current { get; private set; }

	/// <summary>将当前请求与 MCP 传输会话关联。</summary>
	/// <param name="server">服务端。</param>
	public void Bind(McpServer server)
	{
		McpServer session = server;
		Current = FromSessionId(session.SessionId);
	}

	/// <summary>根据会话标识生成用于存储的绑定键。</summary>
	/// <param name="sessionId">会话标识。</param>
	/// <returns>用于标识 MCP 传输会话的键；没有匹配结果时为 null。</returns>
	public static McpTransportSessionKey? FromSessionId(string? sessionId)
	{
		if (string.IsNullOrWhiteSpace(sessionId)) return null;
		byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes(sessionId));
		return McpTransportSessionKey.FromDigest(digest);
	}
}
