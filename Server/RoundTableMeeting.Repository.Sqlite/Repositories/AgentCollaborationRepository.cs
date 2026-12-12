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
    public async Task<IReadOnlyDictionary<Guid, AgentConnectionSession>> CurrentConnectionsAsync(Guid meetingId, CancellationToken ct) =>
        await (from cursor in dbContext.AgentContextCursors
               join session in dbContext.AgentConnectionSessions on cursor.CurrentConnectionId equals session.ID
               where cursor.MeetingId == meetingId && session.MeetingId == meetingId &&
                   cursor.ParticipantId == session.ParticipantId && cursor.ConnectionGeneration == session.ConnectionGeneration
               select session).AsNoTracking().ToDictionaryAsync(session => session.ID, ct);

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
