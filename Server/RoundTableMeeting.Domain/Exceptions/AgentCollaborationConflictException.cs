using System;

namespace RoundTableMeeting.Domain.Exceptions;

/// <summary>Agent协作操作与现有状态冲突异常。</summary>
public sealed class AgentCollaborationConflictException : Exception
{
	/// <summary>初始化Agent协作操作与现有状态冲突异常。</summary>
	/// <param name="message">消息。</param>
	/// <param name="innerException">触发此异常的原始异常。</param>
	public AgentCollaborationConflictException(string message, Exception? innerException = null)
		: base(message, innerException)
	{
	}
}
