using RoundTableMeeting.Domain.AgentCollaboration;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Domain.Repositories;

/// <summary>按连接代次与绑定版本执行断开或接管，并分批读取待核对连接。</summary>
public interface IAgentRecoveryRepository
{
    /// <summary>按连接标识查找持久化会话。</summary>
    /// <param name="connectionSessionId">连接会话标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>Agent 在会议中的连接会话；没有匹配结果时为 null。</returns>
    Task<AgentConnectionSession?> FindConnectionAsync(Guid connectionSessionId, CancellationToken cancellationToken = default);
    /// <summary>在创建替代连接的事务内，将匹配旧绑定的连接标记为已被接管。</summary>
    /// <param name="fence">预期的连接标识、代次和绑定版本。</param>
    /// <param name="replacementId">替代标识。</param>
    /// <param name="now">本次操作使用的时间。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>旧连接匹配并成功让出活动连接位置时为 true。</returns>
    Task<bool> SupersedeAsync(AgentConnectionFence fence, Guid replacementId, DateTimeOffset now, CancellationToken cancellationToken = default);
    /// <summary>仅在持久化连接仍与预期代次、版本和传输绑定匹配时标记断开。</summary>
    /// <param name="fence">预期的连接标识、代次和绑定版本。</param>
    /// <param name="reason">原因。</param>
    /// <param name="now">本次操作使用的时间。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>本次确实更新了连接时为 true。</returns>
    Task<bool> DisconnectAsync(AgentConnectionFence fence, string reason, DateTimeOffset now, CancellationToken cancellationToken = default);
    /// <summary>按连接标识顺序分批读取仍处于激活中或已连接状态的记录。</summary>
    /// <param name="afterId">上一批末尾的标识；为空时从头读取。</param>
    /// <param name="limit">最大返回条数。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>游标之后的一批连接；空列表表示扫描结束。</returns>
    Task<IReadOnlyList<AgentConnectionSession>> ListUnsettledBatchAsync(Guid? afterId, int limit, CancellationToken cancellationToken = default);
}
