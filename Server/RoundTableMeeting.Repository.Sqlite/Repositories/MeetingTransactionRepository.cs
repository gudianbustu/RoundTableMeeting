using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using System;
using System.Threading;
using System.Threading.Tasks;
using Materal.Extensions.DependencyInjection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Domain.Exceptions;
using RoundTableMeeting.Domain.UnitOfWork;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <inheritdoc/>
public sealed class MeetingTransactionRepository(RoundTableMeetingDbContext dbContext, IUnitOfWork unitOfWork, IRoomChangeListener? listener = null, CommittedNotifications? notifications = null) : IMeetingTransactionRepository, IScopedDependency<IMeetingTransactionRepository>, IScopedDependency, IRegisterType, IRegisterType<IMeetingTransactionRepository>
{
	private bool running;

	/// <inheritdoc/>
	public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default(CancellationToken))
	{
		ArgumentNullException.ThrowIfNull(action, "action");
		if (running || dbContext.Database.CurrentTransaction != null)
		{
			throw new InvalidOperationException("Nested meeting transactions are not supported.");
		}
		running = true;
		IDbContextTransaction? transaction = null;
		SqliteTransaction? sqliteTransaction = null;
        var accounts = new HashSet<Guid>();
        var members = new HashSet<Guid>();
        bool recovery = false;
        var changes = new List<(string Kind, Guid Room, Guid? Member, RoomScene? Scene, long? AgentEpoch)>();
        T result2;
		try
		{
			await dbContext.Database.OpenConnectionAsync(cancellationToken);
			SqliteConnection connection = (SqliteConnection)dbContext.Database.GetDbConnection();
			sqliteTransaction = connection.BeginTransaction(deferred: false);
			transaction = (await dbContext.Database.UseTransactionAsync(sqliteTransaction, cancellationToken)) ?? throw new InvalidOperationException("The SQLite transaction could not be attached to EF Core.");
			dbContext.CaptureRoomChanges = async ct =>
            {
                if (listener != null) await CaptureChanges(changes,ct);
                if (notifications == null) return;
                foreach (var entry in dbContext.ChangeTracker.Entries<AccountEventTarget>().Where(e => e.State == EntityState.Added))
                    accounts.Add(entry.Entity.UserId);
                foreach (var entry in dbContext.ChangeTracker.Entries<SessionLeaveDelivery>().Where(e => e.State == EntityState.Added))
                    members.Add(entry.Entity.ParticipantId);
                foreach (var entry in dbContext.ChangeTracker.Entries<MeetingParticipant>().Where(e => e.State == EntityState.Modified || e.State == EntityState.Deleted))
                {
                    if (entry.Entity.ParticipantType != ParticipantType.Agent) continue;
                    if (entry.State == EntityState.Deleted) { members.Add(entry.Entity.ID); continue; }
                    // RegisterEdit can mark every property modified, including on an ordinary heartbeat.
                    var prior = await entry.GetDatabaseValuesAsync(ct);
                    if (prior == null || !Equals(prior[nameof(MeetingParticipant.AgentRequestId)], entry.Entity.AgentRequestId)
                        || !Equals(prior[nameof(MeetingParticipant.PluginMode)], entry.Entity.PluginMode)
                        || !Equals(prior[nameof(MeetingParticipant.MembershipState)], entry.Entity.MembershipState))
                        members.Add(entry.Entity.ID);
                }
                recovery |= dbContext.ChangeTracker.Entries<AgentConnectionSession>().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);
            };
            T result = await action(cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);
			await transaction.CommitAsync(cancellationToken);
			result2 = result;
		}
		catch (DbUpdateException ex) when (IsParticipantUniqueConflict(ex))
		{
			if (transaction != null)
			{
				await transaction.RollbackAsync(CancellationToken.None);
			}
			throw new MeetingJoinConflictException("The meeting participant conflicts with an existing participant.", ex);
		}
		catch (DbUpdateException ex3) when (IsAgentCollaborationConflict(ex3))
		{
			if (transaction != null)
			{
				await transaction.RollbackAsync(CancellationToken.None);
			}
			throw new AgentCollaborationConflictException("The Agent collaboration operation conflicted with existing state.", ex3);
		}
		catch
		{
			if (transaction != null)
			{
				await transaction.RollbackAsync(CancellationToken.None);
			}
			throw;
		}
		finally
		{
			dbContext.CaptureRoomChanges = null;
            running = false;
			if (dbContext.Database.CurrentTransaction != null)
			{
				await dbContext.Database.UseTransactionAsync(null, CancellationToken.None);
			}
			if (transaction != null)
			{
				await transaction.DisposeAsync();
			}
			sqliteTransaction?.Dispose();
			await dbContext.Database.CloseConnectionAsync();
			dbContext.ChangeTracker.Clear();
		}
        foreach (var account in accounts) notifications!.Account(account);
        foreach (var member in members) notifications!.Member(member);
        if (recovery) notifications!.Recovery.Notify();
        foreach (var change in changes)
            listener!.Changed(change.Kind, change.Room, change.Member, change.Scene?.ExtensionId, change.Scene?.Generation ?? Guid.Empty, change.AgentEpoch);
        return result2;
	}

    private async Task CaptureChanges(List<(string Kind, Guid Room, Guid? Member, RoomScene? Scene, long? AgentEpoch)> changes, CancellationToken ct)
    {
        foreach (var scene in dbContext.ChangeTracker.Entries<RoomScene>().Where(e => e.State == EntityState.Added))
            changes.Add(("enter", scene.Entity.MeetingId, null, scene.Entity, null));
        foreach (var room in dbContext.ChangeTracker.Entries<Meeting>().Where(e => e.State == EntityState.Deleted).ToList())
            changes.Add(("roomDeleted", room.Entity.ID, null, null, null));
        foreach (var entry in dbContext.ChangeTracker.Entries<MeetingParticipant>().Where(e =>
            e.State == EntityState.Added || e.State == EntityState.Modified && e.Property(p => p.MembershipState).IsModified).ToList())
        {
            var member = entry.Entity;
            var scene = dbContext.Set<RoomScene>().Local.FirstOrDefault(r => r.MeetingId == member.MeetingId)
                ?? await dbContext.Set<RoomScene>().SingleOrDefaultAsync(r => r.MeetingId == member.MeetingId, ct);
            if (scene?.ExtensionId == null) continue;
            if (entry.State == EntityState.Modified)
            {
                var original = await entry.GetDatabaseValuesAsync(ct);
                if (original?.GetValue<MeetingMembershipState>(nameof(member.MembershipState)) == member.MembershipState) continue;
            }
            changes.Add((member.MembershipState == MeetingMembershipState.Joined ? "memberJoined" : "memberLeft",member.MeetingId,member.ID,scene,member.ParticipantType == ParticipantType.Agent ? member.RemovalEpoch : null));
        }
    }

    private static bool IsParticipantUniqueConflict(DbUpdateException exception)
	{
		return exception.InnerException is SqliteException { SqliteErrorCode: 19 } ex && (ex.Message.Contains("IX_MeetingParticipants_MeetingId_NormalizedDisplayName", StringComparison.Ordinal) || ex.Message.Contains("IX_MeetingParticipants_MeetingId_UserId", StringComparison.Ordinal) || ex.Message.Contains("MeetingParticipants.MeetingId, MeetingParticipants.NormalizedDisplayName", StringComparison.Ordinal) || ex.Message.Contains("MeetingParticipants.MeetingId, MeetingParticipants.UserId", StringComparison.Ordinal));
	}

	private static bool IsAgentCollaborationConflict(DbUpdateException exception)
	{
		return exception.InnerException is SqliteException { SqliteErrorCode: 19, SqliteExtendedErrorCode: 2067 } ex && (ex.Message.Contains("IX_AgentConnectionSessions_MeetingId_ParticipantId", StringComparison.Ordinal) || ex.Message.Contains("IX_AgentConnectionSessions_McpTransportBinding", StringComparison.Ordinal) || ex.Message.Contains("AgentConnectionSessions.MeetingId, AgentConnectionSessions.ParticipantId", StringComparison.Ordinal) || ex.Message.Contains("AgentConnectionSessions.McpTransportBinding", StringComparison.Ordinal) || ex.Message.Contains("IX_AgentContextCursors_MeetingId_ParticipantId", StringComparison.Ordinal) || ex.Message.Contains("AgentContextCursors.MeetingId, AgentContextCursors.ParticipantId", StringComparison.Ordinal));
	}
}
