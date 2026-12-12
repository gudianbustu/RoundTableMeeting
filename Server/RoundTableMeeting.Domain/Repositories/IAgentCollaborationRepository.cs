using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Domain.Repositories;

/// <summary>读取指定会议内的 Agent 连接会话和参会者游标。</summary>
public interface IAgentCollaborationRepository
{
    /// <summary>批量读取指定房间内仍被各自成员游标指向的连接。</summary>
    /// <param name="meetingId">房间标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>按连接标识索引的当前会话。</returns>
    Task<IReadOnlyDictionary<Guid, AgentConnectionSession>> CurrentConnectionsAsync(Guid meetingId, CancellationToken ct);

	/// <summary>按连接标识查找持久化会话。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="connectionSessionId">连接会话标识。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>Agent 在会议中的连接会话；没有匹配结果时为 null。</returns>
	Task<AgentConnectionSession?> FindConnectionAsync(Guid meetingId, Guid connectionSessionId, CancellationToken cancellationToken = default(CancellationToken));

	/// <summary>查询参会者在该会议中的 Agent 游标。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="participantId">参会者标识。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>Agent 在会议中持久化的连接和活动位置；没有匹配结果时为 null。</returns>
	Task<AgentContextCursor?> FindCursorAsync(Guid meetingId, Guid participantId, CancellationToken cancellationToken = default(CancellationToken));
}
