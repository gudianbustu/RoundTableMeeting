using System;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

public sealed partial class AgentConnectionSession : BaseEntity
{
	private const long MaximumSequence = 9007199254740991L;

	/// <summary>标识流式 HTTP 传输方式的协议值。</summary>
	public const string StreamableHttpTransport = "mcp-streamable-http";

	/// <summary>会议标识。</summary>
	public Guid MeetingId { get; private set; }

	/// <summary>参会者标识。</summary>
	public Guid ParticipantId { get; private set; }

	/// <summary>传输会话。</summary>
	public string Transport { get; private set; } = "mcp-streamable-http";

	/// <summary>状态。</summary>
	public AgentConnectionState State { get; private set; }

	/// <summary>声明的上下文字符数上限。</summary>
	public int DeclaredContextCharacterLimit { get; private set; }

	/// <summary>MCP传输会话的绑定值。</summary>
	public string McpTransportBinding { get; private set; } = string.Empty;

	/// <summary>连接已建立时间（UTC）。</summary>
	public DateTimeOffset ConnectedAtUtc { get; private set; }

	/// <summary>最近活动时间（UTC）。</summary>
	public DateTimeOffset LastActivityAtUtc { get; private set; }

	/// <summary>连接断开的时间（UTC）。</summary>
	public DateTimeOffset? DisconnectedAtUtc { get; private set; }

	/// <summary>创建时间（UTC）。</summary>
	public DateTimeOffset CreatedAtUtc { get; private set; }

	/// <summary>初始化Agent 在会议中的连接会话。</summary>
	public AgentConnectionSession()
	{
	}

	private AgentConnectionSession(Guid meetingId, Guid participantId, int declaredContextCharacterLimit, string mcpTransportBinding, DateTimeOffset connectedAtUtc)
	{
		if (meetingId == Guid.Empty)
		{
			throw new ArgumentException("Meeting is required.", "meetingId");
		}
		if (participantId == Guid.Empty)
		{
			throw new ArgumentException("Participant is required.", "participantId");
		}
		if (declaredContextCharacterLimit < 1)
		{
			throw new ArgumentOutOfRangeException("declaredContextCharacterLimit");
		}
		McpTransportBinding = NormalizeBinding(mcpTransportBinding);
		MeetingId = meetingId;
		ParticipantId = participantId;
		DeclaredContextCharacterLimit = declaredContextCharacterLimit;
		State = AgentConnectionState.Connected;
		ConnectedAtUtc = connectedAtUtc;
		LastActivityAtUtc = connectedAtUtc;
		CreatedAtUtc = connectedAtUtc;
	}


	/// <summary>更新最近活动时间。</summary>
	/// <param name="activityAtUtc">活动状态时间（UTC）。</param>
	public void Touch(DateTimeOffset activityAtUtc)
	{
		EnsureConnected();
		EnsureActivityTime(activityAtUtc);
		LastActivityAtUtc = activityAtUtc;
	}

	/// <summary>断开当前 Agent 的传输绑定。</summary>
	/// <param name="disconnectedAtUtc">连接断开的时间（UTC）。</param>
	/// <returns>成功完成断开当前 Agent 的传输绑定时为 true。</returns>
	public bool Disconnect(DateTimeOffset disconnectedAtUtc)
	{
		if (State is AgentConnectionState.Disconnected or AgentConnectionState.Superseded)
		{
			return false;
		}
		EnsureActivityTime(disconnectedAtUtc);
		State = AgentConnectionState.Disconnected;
		DisconnectedAtUtc = disconnectedAtUtc;
		LastActivityAtUtc = disconnectedAtUtc;
		return true;
	}

	private void EnsureConnected()
	{
		if (State != AgentConnectionState.Connected)
		{
			throw new InvalidOperationException("The connection is disconnected.");
		}
	}

	private void EnsureActivityTime(DateTimeOffset value)
	{
		if (value < LastActivityAtUtc)
		{
			throw new ArgumentOutOfRangeException("value");
		}
	}

	private static string NormalizeBinding(string value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			throw new ArgumentException("MCP transport binding is required.", "value");
		}
		string text = value.Trim();
		if (text.Length > 128)
		{
			throw new ArgumentException("MCP transport binding is too long.", "value");
		}
		return text;
	}
}
