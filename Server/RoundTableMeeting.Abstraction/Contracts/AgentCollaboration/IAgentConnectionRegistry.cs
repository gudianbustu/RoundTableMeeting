using System;

namespace RoundTableMeeting.Abstraction.Services;

/// <summary>管理进程内 MCP 传输会话与会议 Agent 身份之间的绑定。</summary>
public interface IAgentConnectionRegistry
{
    /// <summary>独占传输会话的绑定操作，防止两个加入请求交错注册。</summary>
    /// <param name="transportSession">请求所绑定的 MCP 传输会话。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>调用方必须释放的异步租约。</returns>
    ValueTask<IAsyncDisposable> ReserveTransportAsync(McpTransportSessionKey transportSession, CancellationToken cancellationToken = default);

    /// <summary>在原绑定符合预期时启用新登记。</summary>
    /// <param name="transportSession">请求所绑定的 MCP 传输会话。</param>
    /// <param name="registration">要核对或登记的连接绑定。</param>
    /// <param name="expectedPrevious">操作开始时预期存在的上一条绑定。</param>
    /// <returns>新绑定成功生效时为 true。</returns>
    bool TryActivate(McpTransportSessionKey transportSession, AgentConnectionRegistration registration, AgentConnectionRegistration? expectedPrevious);

    /// <summary>在登记信息仍匹配时撤销连接绑定。</summary>
    /// <param name="registration">要核对或登记的连接绑定。</param>
    /// <returns>成功撤销匹配的登记时为 true。</returns>
    bool Retire(AgentConnectionRegistration registration);

    /// <summary>获取与当前登记绑定的取消令牌。</summary>
    /// <param name="transportSession">请求所绑定的 MCP 传输会话。</param>
    /// <param name="registration">要核对或登记的连接绑定。</param>
    /// <returns>连接登记失效时触发的令牌。</returns>
    CancellationToken GetBindingCancellationToken(McpTransportSessionKey transportSession, AgentConnectionRegistration registration);

    /// <summary>终止指定会议的全部已登记连接。</summary>
    /// <param name="meetingId">会议标识。</param>
    void TerminateMeeting(Guid meetingId);

	/// <summary>检查传输会话是否已登记。</summary>
	/// <param name="transportSession">请求所绑定的 MCP 传输会话。</param>
	/// <returns>该传输会话存在绑定时为 true。</returns>
	bool ContainsTransport(McpTransportSessionKey transportSession);

	/// <summary>核对指定会议、参会者、连接和传输绑定是否仍然匹配。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="participantId">参会者标识。</param>
	/// <param name="connectionSessionId">连接会话标识。</param>
	/// <param name="transportBinding">传输会话的绑定值。</param>
	/// <returns>指定绑定仍有效时为 true。</returns>
	bool IsRegistered(Guid meetingId, Guid participantId, Guid connectionSessionId, string transportBinding);

	/// <summary>列出会议中当前登记的连接绑定。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <returns>Agent连接登记信息列表。</returns>
	IReadOnlyList<AgentConnectionRegistration> ListRegistrations(Guid meetingId);

	/// <summary>移除属于该传输会话的所有绑定。</summary>
	/// <param name="transportSession">请求所绑定的 MCP 传输会话。</param>
	/// <returns>被移除的登记，供断线补偿使用。</returns>
	IReadOnlyList<AgentConnectionRegistration> RemoveRegistrations(McpTransportSessionKey transportSession);

	/// <summary>查找 MCP 传输会话当前绑定的 Agent 登记。</summary>
	/// <param name="transportSession">请求所绑定的 MCP 传输会话。</param>
	/// <param name="registration">输出参数，成功时为当前会话的连接登记。</param>
	/// <returns>找到有效登记时为 true，并通过 registration 输出。</returns>
	bool TryGetRegistration(McpTransportSessionKey transportSession, out AgentConnectionRegistration registration);

	/// <summary>尝试为传输会话登记连接。</summary>
	/// <param name="transportSession">请求所绑定的 MCP 传输会话。</param>
	/// <param name="registration">要核对或登记的连接绑定。</param>
	/// <returns>成功登记或确认绑定时为 true。</returns>
	bool TryRegister(McpTransportSessionKey transportSession, AgentConnectionRegistration registration);

	/// <summary>撤销与给定连接标识匹配的传输绑定。</summary>
	/// <param name="transportSession">请求所绑定的 MCP 传输会话。</param>
	/// <param name="connectionSessionId">连接会话标识。</param>
	/// <returns>移除了匹配的连接登记时为 true。</returns>
	bool Unregister(McpTransportSessionKey transportSession, Guid connectionSessionId);
}
