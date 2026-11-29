using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Domain.Repositories;

public interface IAgentCollaborationRepository
{

	Task<AgentConnectionSession?> FindConnectionAsync(Guid meetingId, Guid connectionSessionId, CancellationToken cancellationToken = default(CancellationToken));

	Task<AgentContextCursor?> FindCursorAsync(Guid meetingId, Guid participantId, CancellationToken cancellationToken = default(CancellationToken));
}
