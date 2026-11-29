using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public interface IAgentActivityService
{
    Task<IReadOnlyList<AgentActivityDto>> ListAsync(Guid meetingId, CancellationToken cancellationToken = default);
    Task<AgentActivityDto?> FindAsync(Guid meetingId, Guid participantId, CancellationToken cancellationToken = default);
}
