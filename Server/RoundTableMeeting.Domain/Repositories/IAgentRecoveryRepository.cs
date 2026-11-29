using RoundTableMeeting.Domain.AgentCollaboration;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Domain.Repositories;

public interface IAgentRecoveryRepository
{
    Task<AgentConnectionSession?> FindConnectionAsync(Guid connectionSessionId, CancellationToken cancellationToken = default);
    Task<bool> SupersedeAsync(AgentConnectionFence fence, Guid replacementId, DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<bool> DisconnectAsync(AgentConnectionFence fence, string reason, DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AgentConnectionSession>> ListUnsettledBatchAsync(Guid? afterId, int limit, CancellationToken cancellationToken = default);
}
