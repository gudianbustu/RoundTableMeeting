using System;

namespace RoundTableMeeting.Abstraction.Services;

/// <summary>用于标识 MCP 传输会话的键。</summary>
public readonly record struct McpTransportSessionKey
{
	private readonly Guid value;

	private McpTransportSessionKey(Guid value)
	{
		this.value = value;
	}

	/// <summary>是否为为空。</summary>
	public bool IsEmpty => value == Guid.Empty;

	/// <summary>取得用于存储和核对的会话绑定值。</summary>
	/// <returns>用于存储并匹配传输会话的绑定值。</returns>
	public string ToStorageBinding()
	{
		if (value == Guid.Empty)
		{
			throw new InvalidOperationException("An empty MCP session key cannot be persisted.");
		}

		return value.ToString("N");
	}

	/// <summary>从已有摘要构造传输会话键。</summary>
	/// <param name="digest">摘要值。</param>
	/// <returns>用于标识 MCP 传输会话的键。</returns>
	public static McpTransportSessionKey FromDigest(ReadOnlySpan<byte> digest)
	{
		if (digest.Length < 16)
		{
			throw new ArgumentException("A session digest must contain at least 16 bytes.", nameof(digest));
		}

		return new McpTransportSessionKey(new Guid(digest[..16]));
	}

	/// <inheritdoc/>
	public override string ToString() => "mcp-session-key";
}
