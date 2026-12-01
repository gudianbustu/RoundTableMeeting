using Materal.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.AgentCollaboration;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <inheritdoc/>
public sealed class AgentRecoveryRepository(RoundTableMeetingDbContext db)
    : IAgentRecoveryRepository, IScopedDependency<IAgentRecoveryRepository>
{
    /// <inheritdoc/>
    public Task<AgentConnectionSession?> FindConnectionAsync(Guid connectionSessionId, CancellationToken cancellationToken = default)
        => db.AgentConnectionSessions.AsNoTracking().SingleOrDefaultAsync(item => item.ID == connectionSessionId, cancellationToken);

    /// <inheritdoc/>
    public async Task<bool> SupersedeAsync(AgentConnectionFence fence, Guid replacementId, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        if (replacementId == Guid.Empty || replacementId == fence.ConnectionSessionId)
            throw new ArgumentException("A new replacement connection is required.", nameof(replacementId));
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Takeover requires the transaction that inserts the replacement and changes its current pointer.");
        // Release the filtered active slot before EF inserts the new connection. The forward replacement
        // reference must exist when the enclosing transaction commits; a failed insertion rolls everything back.
        await db.Database.ExecuteSqlRawAsync("PRAGMA defer_foreign_keys = ON", cancellationToken);
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE AgentConnectionSessions
            SET State = 'Superseded', SupersededByConnectionId = {replacementId},
                DisconnectedAtUtc = {now}, LastActivityAtUtc = {now}, DisconnectReason = 'connection_taken_over'
            WHERE ID = {fence.ConnectionSessionId} AND MeetingId = {fence.MeetingId} AND ParticipantId = {fence.ParticipantId}
              AND ConnectionGeneration = {fence.ConnectionGeneration} AND BindingVersion = {fence.BindingVersion}
              AND McpTransportBinding = {fence.TransportBinding} AND State IN ('Activating', 'Connected', 'Disconnected') AND LastActivityAtUtc <= {now}
              AND EXISTS (SELECT 1 FROM AgentContextCursors p WHERE p.MeetingId = AgentConnectionSessions.MeetingId
                  AND p.ParticipantId = AgentConnectionSessions.ParticipantId AND p.CurrentConnectionId = AgentConnectionSessions.ID
                  AND p.ConnectionGeneration = AgentConnectionSessions.ConnectionGeneration)
              AND EXISTS (SELECT 1 FROM Meetings m WHERE m.ID = AgentConnectionSessions.MeetingId AND m.LifecycleState = 'Active')
            """, cancellationToken) == 1;
    }

    /// <inheritdoc/>
    public async Task<bool> DisconnectAsync(AgentConnectionFence fence, string reason, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 64) throw new ArgumentException("Disconnect reason is required.", nameof(reason));
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE AgentConnectionSessions
            SET State = 'Disconnected', DisconnectedAtUtc = {now}, LastActivityAtUtc = {now}, DisconnectReason = {reason}
            WHERE ID = {fence.ConnectionSessionId} AND MeetingId = {fence.MeetingId} AND ParticipantId = {fence.ParticipantId}
              AND ConnectionGeneration = {fence.ConnectionGeneration} AND BindingVersion = {fence.BindingVersion}
              AND McpTransportBinding = {fence.TransportBinding} AND State IN ('Activating', 'Connected') AND LastActivityAtUtc <= {now}
              AND EXISTS (SELECT 1 FROM AgentContextCursors p WHERE p.MeetingId = AgentConnectionSessions.MeetingId
                  AND p.ParticipantId = AgentConnectionSessions.ParticipantId AND p.CurrentConnectionId = AgentConnectionSessions.ID
                  AND p.ConnectionGeneration = AgentConnectionSessions.ConnectionGeneration)
            """, cancellationToken) == 1;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AgentConnectionSession>> ListUnsettledBatchAsync(Guid? afterId, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 1000);
        // Use the stored UUID's SQLite ordering for both the boundary and ordering.
        // Offset paging would skip rows as earlier connections leave the candidate set.
        return afterId is Guid previous
            ? await db.AgentConnectionSessions.FromSqlInterpolated($"""
                SELECT * FROM AgentConnectionSessions WHERE State IN ('Activating', 'Connected') AND ID > {previous}
                ORDER BY ID LIMIT {limit}
                """).AsNoTracking().ToArrayAsync(cancellationToken)
            : await db.AgentConnectionSessions.AsNoTracking().Where(item => item.State == AgentConnectionState.Activating || item.State == AgentConnectionState.Connected)
                .OrderBy(item => item.ID).Take(limit).ToArrayAsync(cancellationToken);
    }
}
