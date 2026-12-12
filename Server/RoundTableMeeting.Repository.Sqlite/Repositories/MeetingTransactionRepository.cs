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
        var changes = new HashSet<Guid>();
        T result2;
		try
		{
			await dbContext.Database.OpenConnectionAsync(cancellationToken);
			SqliteConnection connection = (SqliteConnection)dbContext.Database.GetDbConnection();
			sqliteTransaction = connection.BeginTransaction(deferred: false);
			transaction = (await dbContext.Database.UseTransactionAsync(sqliteTransaction, cancellationToken)) ?? throw new InvalidOperationException("The SQLite transaction could not be attached to EF Core.");
            dbContext.SavingChanges += Capture;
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
            dbContext.SavingChanges -= Capture;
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
        foreach (var room in changes) await listener!.CommittedAsync(room);
        return result2;

        void Capture(object? sender, SavingChangesEventArgs args)
        {
            if (listener is null && notifications is null) return;
            foreach (var entry in dbContext.ChangeTracker.Entries())
            {
                if (entry.State is EntityState.Unchanged or EntityState.Detached) continue;
                switch (entry.Entity)
                {
                    case SceneChange change when listener != null && entry.State == EntityState.Added:
                        changes.Add(change.Room);
                        break;
                    case AccountEventTarget account when notifications != null && entry.State == EntityState.Added:
                        accounts.Add(account.UserId);
                        break;
                    case SessionLeaveDelivery leave when notifications != null && entry.State == EntityState.Added:
                        members.Add(leave.ParticipantId);
                        break;
                    // 普通插件心跳仅更新在线时间。资格和控制变更才需要重新检查会话。
                    case MeetingParticipant { ParticipantType: ParticipantType.Agent } agent
                        when notifications != null && entry.State is EntityState.Modified or EntityState.Deleted:
                        members.Add(agent.ID);
                        break;
                    case AgentConnectionSession when notifications != null:
                        recovery = true;
                        break;
                }
            }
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
