using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Materal.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <inheritdoc/>
public sealed class AgentCollaborationRepository(RoundTableMeetingDbContext dbContext) : IAgentCollaborationRepository, IScopedDependency<IAgentCollaborationRepository>, IScopedDependency, IRegisterType, IRegisterType<IAgentCollaborationRepository>
{

	/// <inheritdoc/>
	public Task<AgentConnectionSession?> FindConnectionAsync(Guid meetingId, Guid connectionSessionId, CancellationToken cancellationToken = default(CancellationToken))
	{
		return dbContext.AgentConnectionSessions.AsNoTracking().SingleOrDefaultAsync((AgentConnectionSession x) => x.MeetingId == meetingId && x.ID == connectionSessionId, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<AgentContextCursor?> FindCursorAsync(Guid meetingId, Guid participantId, CancellationToken cancellationToken = default(CancellationToken))
	{
		return dbContext.AgentContextCursors.AsNoTracking().SingleOrDefaultAsync((AgentContextCursor x) => x.MeetingId == meetingId && x.ParticipantId == participantId, cancellationToken);
	}
}
