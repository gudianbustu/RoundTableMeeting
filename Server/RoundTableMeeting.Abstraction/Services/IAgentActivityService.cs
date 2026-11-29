using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>读取会议中 Agent 的活动快照。</summary>
public interface IAgentActivityService
{
    /// <summary>读取会议中各 Agent 的活动快照。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>该会议的 Agent 活动列表。</returns>
    Task<IReadOnlyList<AgentActivityDto>> ListAsync(Guid meetingId, CancellationToken cancellationToken = default);
    /// <summary>读取指定参会者最后提交的 Agent 活动快照。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>已持久化的活动状态；无快照时为 null。</returns>
    Task<AgentActivityDto?> FindAsync(Guid meetingId, Guid participantId, CancellationToken cancellationToken = default);
}
