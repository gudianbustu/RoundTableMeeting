using System.Reflection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Internal;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.AgentCollaboration;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Repository.Sqlite.Migrations;
using RoundTableMeeting.Repository.Sqlite.Repositories;

namespace RoundTableMeeting.Repository.Sqlite.Tests;

public sealed partial class AgentRecoveryMigrationTests
{
    private const string RecoveryMigration = "20260909083700_AddAgentRecoveryState";
    private const string Previous = "20260904073122_AddAgentCollaboration";
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-09-09T00:00:00Z");

    [Fact]
    public async Task CurrentLeaseSchemaPreservesTriggersAndRejectsLegacyModeInBothTables()
    {
        using var fixture = new Fixture();
        await using var db = fixture.Open();
        var ct = TestContext.Current.CancellationToken;
        await db.Database.MigrateAsync("20261125081526_AddMeetingAvatarColors", ct);
        var triggers = db.Database.SqlQueryRaw<string>("SELECT sql AS Value FROM sqlite_schema WHERE type = 'trigger' ORDER BY name");
        var before = await triggers.ToArrayAsync(ct);
        Assert.NotEmpty(before);
        await db.Database.MigrateAsync("20261129041914_RequireCurrentAgentLeaseMode", ct);
        Assert.Equal(before.Select(sql => sql.ReplaceLineEndings()), (await triggers.ToArrayAsync(ct)).Select(sql => sql.ReplaceLineEndings()));
        var definitions = await db.Database.SqlQueryRaw<string>(
            "SELECT sql AS Value FROM sqlite_schema WHERE type = 'table' AND name IN ('AgentConnectionSessions', 'AgentContextCursors')").ToArrayAsync(ct);
        Assert.Equal(2, definitions.Length);
        Assert.All(definitions, sql =>
        {
            Assert.Contains("DEFAULT 'explicit_ack_v1'", sql);
            Assert.DoesNotContain("legacy_v1", sql);
        });
    }

    [Fact]
    public async Task AvatarColorUpgradePreservesSlotsAndDowngradeRestoresTriggers()
    {
        using var fixture = new Fixture();
        await using var db = fixture.Open();
        var ct = TestContext.Current.CancellationToken;
        const string previous = "20261129041914_RequireCurrentAgentLeaseMode";
        await db.Database.MigrateAsync(previous, ct);
        var triggers = db.Database.SqlQueryRaw<string>(
            "SELECT sql AS Value FROM sqlite_schema WHERE type = 'trigger' ORDER BY name");
        var before = await triggers.ToArrayAsync(ct);

        var user = UserAccount.Create("color", "Color");
        user.InitializePasswordHash("test-hash");
        var meeting = Meeting.Create("Colors", null, user.ID, Now);
        var member = MeetingParticipant.CreateHuman(meeting.ID, user.ID, "Color", Now);
        db.AddRange(user, meeting);
        await db.SaveChangesAsync(ct);
        await LegacyMeetingParticipantSeed.InsertAsync(db, member);
        var avatars = new AvatarRepository(db);
        await avatars.SetAccountAsync(user.ID, "/first", ct);
        Assert.Equal(0, Assert.Single(await avatars.ListColorsAsync(meeting.ID, "/first", ct)).Slot);

        await db.Database.MigrateAsync("20261130000100_AllocateAvatarColorsInDomain", ct);
        Assert.Equal(before.Length - 3, (await triggers.ToArrayAsync(ct)).Length);
        Assert.Equal(member.ID, Assert.Single(await avatars.ListColorsAsync(meeting.ID, "/first", ct)).ParticipantId);
        await avatars.SetAccountAsync(user.ID, "/second", ct);
        Assert.Empty(await avatars.ListColorsAsync(meeting.ID, "/second", ct));

        await db.Database.MigrateAsync(previous, ct);
        Assert.Equal(before.Select(s => s.ReplaceLineEndings()), (await triggers.ToArrayAsync(ct)).Select(s => s.ReplaceLineEndings()));
        await avatars.SetAccountAsync(user.ID, "/third", ct);
        Assert.Equal(0, Assert.Single(await avatars.ListColorsAsync(meeting.ID, "/third", ct)).Slot);
    }

    [Fact]
    public async Task UpgradeBackfillsOwnershipAndExactUnicodeContextWithoutInventingConfirmation()
    {
        using var fixture = new Fixture();
        await using var db = fixture.Open();
        var seed = await SeedOldAsync(db);
        await db.Database.MigrateAsync(RecoveryMigration, cancellationToken: TestContext.Current.CancellationToken);
        db.ChangeTracker.Clear();
        var connection = await db.AgentConnectionSessions.SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
        var cursor = await db.AgentContextCursors.SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
        var initial = await db.AgentInitialContextDeliveries.SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(seed.ConnectionId, connection.ID);
        Assert.Equal(connection.ID, cursor.CurrentConnectionId);
        Assert.Equal(1, cursor.ConnectionGeneration);
        Assert.Equal(connection.ConnectionGeneration, cursor.ConnectionGeneration);
        Assert.Equal("legacy_v1", cursor.RequiredReliabilityMode);
        Assert.Equal(2, cursor.FirstJoinSnapshotSequence);
        Assert.Equal(2, cursor.DeliveredThroughSequence);
        Assert.Equal(2, cursor.AllocatedThroughSequence);
        Assert.Equal(Now, cursor.ActivityChangedAtUtc);
        Assert.Equal(InitialContextState.Confirmed, initial.State);
        Assert.Equal(Now, initial.ConfirmedAtUtc);
        Assert.Equal(2, initial.DeliveredFirstSequence);
        Assert.Equal(2, initial.DeliveredLastSequence);
        Assert.Equal(1, initial.TruncatedMessageCount);
        Assert.Equal(seed.LastBlockLength, initial.DeliveredCharacterCount);
        Assert.Empty(await db.AgentRecoveryOperations.ToArrayAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.Database.SqlQueryRaw<long>("SELECT count(*) AS Value FROM pragma_foreign_key_check").SingleAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AmbiguousOldIdentityAbortsBeforeChangingSchemaOrOriginalRows()
    {
        using var fixture = new Fixture();
        await using var db = fixture.Open();
        var seed = await SeedOldAsync(db);
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO AgentConnectionSessions SELECT {Guid.NewGuid()}, MeetingId, ParticipantId, Transport, 'Disconnected', DeclaredContextCharacterLimit, InitialSnapshotSequence, InitialContextState, InitialContextConfirmedAtUtc, 'duplicate-binding', ConnectedAtUtc, LastActivityAtUtc, {Now}, CreatedAtUtc FROM AgentConnectionSessions", cancellationToken: TestContext.Current.CancellationToken);
        var error = await Assert.ThrowsAsync<SqliteException>(() => db.Database.MigrateAsync(RecoveryMigration, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains(seed.AgentId.ToString(), error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, await db.Database.SqlQueryRaw<long>("SELECT count(*) AS Value FROM AgentConnectionSessions").SingleAsync(cancellationToken: TestContext.Current.CancellationToken));
        await AssertOldSchemaAsync(db);
    }

    [Fact]
    public async Task FailureAfterAllRebuildsRollsBackColumnsPointersNewTablesAndMigrationHistory()
    {
        using var fixture = new Fixture();
        await using (var old = fixture.Open()) await SeedOldAsync(old);
        await using (var failing = fixture.Open(injectFailure: true))
            await Assert.ThrowsAsync<SqliteException>(() => failing.Database.MigrateAsync(RecoveryMigration, cancellationToken: TestContext.Current.CancellationToken));
        await using var read = fixture.Open();
        await AssertOldSchemaAsync(read);
        Assert.Equal(1, await read.Database.SqlQueryRaw<long>("SELECT count(*) AS Value FROM AgentConnectionSessions").SingleAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(2, await read.MeetingMessages.CountAsync(cancellationToken: TestContext.Current.CancellationToken));
        await read.Database.MigrateAsync(RecoveryMigration, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(await read.AgentInitialContextDeliveries.ToArrayAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CompositeCurrentPointerRejectsWrongGenerationAndInitialSnapshotRejectsNullRange()
    {
        using var fixture = new Fixture();
        await using var db = fixture.Open();
        await SeedOldAsync(db);
        await db.Database.MigrateAsync(RecoveryMigration, cancellationToken: TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<SqliteException>(() => db.Database.ExecuteSqlRawAsync("UPDATE AgentContextCursors SET ConnectionGeneration = 2", cancellationToken: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<SqliteException>(() => db.Database.ExecuteSqlRawAsync("UPDATE AgentInitialContextDeliveries SET DeliveredFirstSequence = NULL", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.Database.SqlQueryRaw<long>("SELECT ConnectionGeneration AS Value FROM AgentContextCursors").SingleAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task OwnershipGuardsRejectCrossAgentAttemptsReceiptsAndReassignment()
    {
        using var fixture = new Fixture();
        await using var db = fixture.Open();
        var agentId = await SeedConnectedAgentAsync(db);
        var connection = await db.AgentConnectionSessions.SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
        var other = MeetingParticipant.CreateAgent(connection.MeetingId, "Other", Now);
        var otherConnection = AgentCollaborationPersistenceTests.CreateConnectedSession(connection.MeetingId, other.ID, 250, "other-binding", Now);
        var message = await db.MeetingMessages.SingleAsync(item => item.Sequence == 2, cancellationToken: TestContext.Current.CancellationToken);
        var mention = MessageMention.Create(connection.MeetingId, message.ID, agentId, "Worker", 0, 7);
        var task = AgentReplyTask.Create(Guid.NewGuid(), connection.MeetingId, agentId, message.ID, 2,
            mention.ID, MessageAuthorKind.Human, message.AuthorParticipantId, 1, Guid.NewGuid(), Now);
        db.AddRange(other, otherConnection, mention, task);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var wrongAttempt = AgentTaskDeliveryAttempt.Create(task.ID, otherConnection.ID, connection.MeetingId,
            2, 2, 250, 10, false, false, 0, Now);
        db.Add(wrongAttempt);
        var attemptError = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Agent attempt owner mismatch", attemptError.InnerException!.Message);
        db.ChangeTracker.Clear();
        var attempt = AgentTaskDeliveryAttempt.Create(task.ID, connection.ID, connection.MeetingId,
            2, 2, 250, 10, false, false, 0, Now);
        db.Add(attempt);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<SqliteException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE AgentTaskDeliveryAttempts SET ConnectionSessionId = {otherConnection.ID} WHERE ID = {attempt.ID}", cancellationToken: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<SqliteException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE AgentReplyTasks SET AgentParticipantId = {other.ID} WHERE ID = {task.ID}", cancellationToken: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<SqliteException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE AgentConnectionSessions SET ParticipantId = {other.ID} WHERE ID = {connection.ID}", cancellationToken: TestContext.Current.CancellationToken));
        db.Add(AgentRecoveryOperation.ForRetry(connection.MeetingId, other.ID, task.ID,
            Guid.NewGuid(), new string('A', 64), 1, Now));
        var receiptError = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Agent retry receipt owner mismatch", receiptError.InnerException!.Message);
        db.ChangeTracker.Clear();
        var receipt = AgentRecoveryOperation.ForRetry(connection.MeetingId, agentId, task.ID,
            Guid.NewGuid(), new string('A', 64), 1, Now);
        db.Add(receipt);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<SqliteException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE AgentRecoveryOperations SET ParticipantId = {other.ID} WHERE ID = {receipt.ID}", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.Database.SqlQueryRaw<long>("SELECT count(*) AS Value FROM pragma_foreign_key_check").SingleAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task LegacyDatabaseCanDowngradeAndUpgradeWithOwnershipTriggers()
    {
        using var fixture = new Fixture();
        await using var db = fixture.Open();
        var seed = await SeedOldAsync(db);
        await db.Database.MigrateAsync(RecoveryMigration, cancellationToken: TestContext.Current.CancellationToken);
        await db.Database.MigrateAsync(Previous, cancellationToken: TestContext.Current.CancellationToken);
        await AssertOldSchemaAsync(db);
        Assert.Equal(0, await db.Database.SqlQueryRaw<long>(
            "SELECT count(*) AS Value FROM sqlite_master WHERE type = 'trigger' AND name LIKE 'agent_%_owner_%'").SingleAsync(cancellationToken: TestContext.Current.CancellationToken));
        await db.Database.MigrateAsync(RecoveryMigration, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(seed.ConnectionId, (await db.AgentContextCursors.SingleAsync(cancellationToken: TestContext.Current.CancellationToken)).CurrentConnectionId);
        Assert.Equal(6, await db.Database.SqlQueryRaw<long>(
            "SELECT count(*) AS Value FROM sqlite_master WHERE type = 'trigger' AND name LIKE 'agent_%_owner_%'").SingleAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PreparedInitialContextRemainsUnconfirmedAndDowngradeUsesTheNewConfirmationFact()
    {
        using var fixture = new Fixture();
        await using var db = fixture.Open();
        await SeedOldAsync(db);
        await db.Database.ExecuteSqlRawAsync("UPDATE AgentConnectionSessions SET InitialContextState = 'Prepared', InitialContextConfirmedAtUtc = NULL", cancellationToken: TestContext.Current.CancellationToken);
        await db.Database.MigrateAsync(RecoveryMigration, cancellationToken: TestContext.Current.CancellationToken);
        var initial = await db.AgentInitialContextDeliveries.SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(InitialContextState.Prepared, initial.State);
        Assert.Null(initial.ConfirmedAtUtc);
        Assert.True(initial.Confirm(Now.AddSeconds(5)));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        await db.Database.MigrateAsync(Previous, cancellationToken: TestContext.Current.CancellationToken);
        await db.Database.MigrateAsync(RecoveryMigration, cancellationToken: TestContext.Current.CancellationToken);
        db.ChangeTracker.Clear();
        Assert.Equal(Now.AddSeconds(5), (await db.AgentInitialContextDeliveries.SingleAsync(cancellationToken: TestContext.Current.CancellationToken)).ConfirmedAtUtc);
        Assert.Equal(0, await db.Database.SqlQueryRaw<long>(
            "SELECT count(*) AS Value FROM pragma_table_info('AgentConnectionSessions') WHERE name IN ('InitialSnapshotSequence','InitialContextState','InitialContextConfirmedAtUtc')").SingleAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DowngradeWithMissingInitialRecordAbortsWithoutDroppingConnectionOrSchema()
    {
        using var fixture = new Fixture();
        await using var db = fixture.Open();
        await SeedOldAsync(db);
        await db.Database.MigrateAsync(RecoveryMigration, cancellationToken: TestContext.Current.CancellationToken);
        await db.AgentInitialContextDeliveries.ExecuteDeleteAsync(cancellationToken: TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<SqliteException>(() => db.Database.MigrateAsync(Previous, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.AgentConnectionSessions.CountAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("20260909083700_AddAgentRecoveryState", (await db.Database.GetAppliedMigrationsAsync(cancellationToken: TestContext.Current.CancellationToken)).Last());
        Assert.Equal(6, await db.Database.SqlQueryRaw<long>(
            "SELECT count(*) AS Value FROM sqlite_master WHERE type = 'trigger' AND name LIKE 'agent_%_owner_%'").SingleAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TakeoverForwardReferenceIsAtomicAndReleasesTheActiveSlotBeforeReplacementInsert()
    {
        using var fixture = new Fixture();
        await using var db = fixture.Open();
        await SeedConnectedAgentAsync(db);
        var old = await db.AgentConnectionSessions.AsNoTracking().SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
        var fence = new AgentConnectionFence(old.MeetingId, old.ParticipantId, old.ID, 1, 1, old.McpTransportBinding);
        var repository = new AgentRecoveryRepository(db);
        await using (var failed = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken))
        {
            Assert.True(await repository.SupersedeAsync(fence, Guid.NewGuid(), Now, TestContext.Current.CancellationToken));
            await Assert.ThrowsAsync<SqliteException>(() => failed.CommitAsync(TestContext.Current.CancellationToken));
            await failed.RollbackAsync(TestContext.Current.CancellationToken);
        }
        Assert.Equal(AgentConnectionState.Connected, (await repository.FindConnectionAsync(old.ID, TestContext.Current.CancellationToken))!.State);
        var next = AgentConnectionSession.CreateActivating(old.MeetingId, old.ParticipantId, 512, "takeover-binding", 2,
            new string('A', 64), Now);
        var operationId = Guid.NewGuid();
        await using (var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken))
        {
            Assert.True(await repository.SupersedeAsync(fence, next.ID, Now, TestContext.Current.CancellationToken));
            var cursor = await db.AgentContextCursors.SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
            cursor.AssignConnection(next, Now);
            db.Add(next);
            db.Add(AgentInitialContextDelivery.Create(next.MeetingId, next.ParticipantId, next.ID,
                new(0, null, null, null, null, 512, 0, false, false, 0, "agent-context-v1"), Now));
            db.Add(AgentRecoveryOperation.ForJoin(old.MeetingId, old.ParticipantId, "WORKER", operationId,
                new string('B', 64), next.ID, 2, 1, next.McpTransportBinding, Now));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }
        db.ChangeTracker.Clear();
        Assert.Equal(next.ID, (await repository.FindConnectionAsync(old.ID, TestContext.Current.CancellationToken))!.SupersededByConnectionId);
        Assert.Equal(next.ID, (await db.AgentContextCursors.SingleAsync(cancellationToken: TestContext.Current.CancellationToken)).CurrentConnectionId);
        Assert.Equal("explicit_ack_v1", (await db.AgentContextCursors.SingleAsync(cancellationToken: TestContext.Current.CancellationToken)).RequiredReliabilityMode);
        Assert.False(await repository.DisconnectAsync(fence, "transport_closed", Now, TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.Database.SqlQueryRaw<long>("SELECT count(*) AS Value FROM pragma_foreign_key_check").SingleAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    private static async Task<Guid> SeedConnectedAgentAsync(RoundTableMeetingDbContext db)
    {
        await db.Database.MigrateAsync(TestContext.Current.CancellationToken);
        var user = UserAccount.Create("owner", "Owner");
        user.InitializePasswordHash("hash");
        var meeting = Meeting.Create("Recovery", null, user.ID, Now);
        var human = MeetingParticipant.CreateHuman(meeting.ID, user.ID, "Owner", Now);
        var agent = MeetingParticipant.CreateAgent(meeting.ID, "Worker", Now);
        var message = MeetingMessage.CreateParticipant(meeting.ID, 2, human.ID, MessageAuthorKind.Human,
            human.DisplayName, "@Worker", Guid.NewGuid(), Now);
        var connection = AgentCollaborationPersistenceTests.CreateConnectedSession(meeting.ID, agent.ID, 250, "binding", Now);
        var cursor = AgentContextCursor.Create(meeting.ID, agent.ID, 0, Now);
        cursor.AssignConnection(connection, Now);
        db.AddRange(user, meeting, human, agent, message, connection, cursor, AgentCollaborationBoundary.Create(meeting.ID));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        db.ChangeTracker.Clear();
        return agent.ID;
    }

    private static async Task AssertOldSchemaAsync(RoundTableMeetingDbContext db)
    {
        Assert.Equal(0, await db.Database.SqlQueryRaw<long>("SELECT count(*) AS Value FROM pragma_table_info('AgentConnectionSessions') WHERE name = 'ConnectionGeneration'").SingleAsync());
        Assert.Equal(0, await db.Database.SqlQueryRaw<long>("SELECT count(*) AS Value FROM sqlite_master WHERE name IN ('AgentInitialContextDeliveries', 'AgentRecoveryOperations')").SingleAsync());
        Assert.Equal(Previous, (await db.Database.GetAppliedMigrationsAsync()).Last());
    }

    [Fact]
    public async Task RecoveryScanPagesDoNotSkipConnectionsWhenEarlierBatchesAreDisconnected()
    {
        using var fixture = new Fixture();
        await using var db = fixture.Open();
        await SeedConnectedAgentAsync(db);
        var original = await db.AgentConnectionSessions.SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
        for (var index = 0; index < 104; index++)
        {
            var agent = MeetingParticipant.CreateAgent(original.MeetingId, "Batch" + index, Now);
            var connection = AgentConnectionSession.CreateActivating(original.MeetingId, agent.ID, 250, "batch-binding-" + index,
                1, new string('B', 64), Now);
            db.AddRange(agent, connection);
        }
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var repository = new AgentRecoveryRepository(db);
        var seen = new HashSet<Guid>();
        Guid? afterId = null;
        while (true)
        {
            var batch = await repository.ListUnsettledBatchAsync(afterId, 17, TestContext.Current.CancellationToken);
            if (batch.Count == 0) break;
            Assert.InRange(batch.Count, 1, 17);
            foreach (var connection in batch) Assert.True(seen.Add(connection.ID));
            var ids = batch.Select(connection => connection.ID).ToArray();
            await db.AgentConnectionSessions.Where(connection => ids.Contains(connection.ID)).ExecuteUpdateAsync(update => update
                .SetProperty(connection => connection.State, AgentConnectionState.Disconnected)
                .SetProperty(connection => connection.DisconnectedAtUtc, Now), cancellationToken: TestContext.Current.CancellationToken);
            afterId = batch[^1].ID;
        }
        Assert.Equal(105, seen.Count);
        Assert.Empty(await repository.ListUnsettledBatchAsync(null, 1, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("context_invalid")]
    [InlineData("unrecognized_legacy_failure")]
    public async Task LegacyFailedMigrationPreservesCauseAndRetryMetadata(string cause)
    {
        using var fixture = new Fixture();
        await using var db = fixture.Open();
        var seed = await SeedOldAsync(db);
        var message = await db.MeetingMessages.Where(item => item.Sequence == 2)
            .Select(item => new { item.ID, item.MeetingId, item.AuthorParticipantId })
            .SingleAsync(TestContext.Current.CancellationToken);
        var mention = MessageMention.Create(message.MeetingId, message.ID, seed.AgentId, "Worker", 0, 7);
        await LegacyMessageSeed.InsertMentionAsync(db, mention);
        var taskId = Guid.NewGuid();
        var key = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO AgentReplyTasks (ID, MeetingId, AgentParticipantId, TriggerMessageId, TriggerSequence, TriggerMentionId,
                SourceAuthorKind, SourceParticipantId, CandidateFromSequenceExclusive, CandidateToSequenceInclusive,
                ReplyIdempotencyKey, State, FailureCode, FailedAtUtc, CreatedAtUtc)
            VALUES ({taskId}, {message.MeetingId}, {seed.AgentId}, {message.ID}, 2, {mention.ID}, 'Human', {message.AuthorParticipantId},
                1, 2, {key}, 'Failed', {cause}, {Now}, {Now})
            """, cancellationToken: TestContext.Current.CancellationToken);
        await db.Database.MigrateAsync(RecoveryMigration, cancellationToken: TestContext.Current.CancellationToken);
        var task = await db.AgentReplyTasks.Select(t => new
        {
            t.ID, t.ReplyIdempotencyKey, t.FailureCode, t.FailedAtUtc,
            t.RetryExhausted, t.StopReason, t.NextRetryAtUtc, t.CurrentAttemptId
        }).SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(taskId, task.ID);
        Assert.Equal(key, task.ReplyIdempotencyKey);
        Assert.Equal(cause, task.FailureCode);
        Assert.Equal(Now, task.FailedAtUtc);
        Assert.True(task.RetryExhausted);
        Assert.Equal(AgentTaskStopReason.PermanentFailure, task.StopReason);
        Assert.Null(task.NextRetryAtUtc);
        Assert.Null(task.CurrentAttemptId);
    }

    private static async Task<(Guid ConnectionId, Guid AgentId, int LastBlockLength)> SeedOldAsync(RoundTableMeetingDbContext db)
    {
        await db.Database.MigrateAsync(Previous);
        var user = UserAccount.Create("owner", "Owner");
        user.InitializePasswordHash("test-hash");
        var meeting = Meeting.Create("Migration", null, user.ID, Now);
        var human = MeetingParticipant.CreateHuman(meeting.ID, user.ID, "Alice😀", Now);
        var agent = MeetingParticipant.CreateAgent(meeting.ID, "Worker", Now);
        var first = MeetingMessage.CreateParticipant(meeting.ID, 1, human.ID, MessageAuthorKind.Human, human.DisplayName,
            "Earlier history " + new string('x', 300), Guid.NewGuid(), Now);
        var last = MeetingMessage.CreateParticipant(meeting.ID, 2, human.ID, MessageAuthorKind.Human, human.DisplayName,
            "中文😀\\value\r\nnext", Guid.NewGuid(), Now);
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO UserAccounts (ID, Username, NormalizedUsername, Nickname, PasswordHash) VALUES ({user.ID}, {user.Username}, {user.NormalizedUsername}, {user.Nickname}, {user.PasswordHash})");
        await LegacyMeetingSeed.InsertAsync(db, meeting);
        await LegacyMeetingParticipantSeed.InsertAsync(db, human);
        await LegacyMeetingParticipantSeed.InsertAsync(db, agent);
        await LegacyMessageSeed.InsertAsync(db, first);
        await LegacyMessageSeed.InsertAsync(db, last);
        var connectionId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO AgentConnectionSessions
            (ID,MeetingId,ParticipantId,Transport,State,DeclaredContextCharacterLimit,InitialSnapshotSequence,InitialContextState,
             InitialContextConfirmedAtUtc,McpTransportBinding,ConnectedAtUtc,LastActivityAtUtc,CreatedAtUtc)
            VALUES ({connectionId},{meeting.ID},{agent.ID},'mcp-streamable-http','Connected',250,2,'Confirmed',
             {Now},'legacy-binding',{Now},{Now},{Now});
            """);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO AgentContextCursors (ID,MeetingId,ParticipantId,DeliveredThroughSequence,AllocatedThroughSequence,UpdatedAtUtc)
            VALUES ({Guid.NewGuid()},{meeting.ID},{agent.ID},2,2,{Now});
            """);
        var expected = $"messageId={last.ID:D}\nsequence=2\nauthorKind=human\nauthorDisplayName={Escape(last.AuthorDisplayName)}\ncontent={Escape(last.Content)}\n";
        return (connectionId, agent.ID, expected.Length);
    }

    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n");

    private sealed class Fixture : IDisposable
    {
        private readonly string directory = Path.Combine(Path.GetTempPath(), "RoundTableMeetingRecoveryTests", Guid.NewGuid().ToString("N"));
        public Fixture() => Directory.CreateDirectory(directory);
        public RoundTableMeetingDbContext Open(bool injectFailure = false)
        {
            var options = new DbContextOptionsBuilder<RoundTableMeetingDbContext>()
                .UseSqlite($"Data Source={Path.Combine(directory, "recovery.db")};Foreign Keys=True;Pooling=False");
            if (injectFailure) options.ReplaceService<IMigrationsAssembly, FaultedMigrationsAssembly>();
            return new(options.Options);
        }
        public void Dispose() => Directory.Delete(directory, recursive: true);
    }

#pragma warning disable EF1001
    public sealed class FaultedMigrationsAssembly(ICurrentDbContext currentContext, IDbContextOptions options,
        IMigrationsIdGenerator generator, IDiagnosticsLogger<DbLoggerCategory.Migrations> logger)
        : MigrationsAssembly(currentContext, options, generator, logger)
    {
        public override Migration CreateMigration(TypeInfo migrationClass, string activeProvider) =>
            migrationClass.AsType() == typeof(AddAgentRecoveryState)
                ? new FailAfterRecoveryMigration { ActiveProvider = activeProvider }
                : base.CreateMigration(migrationClass, activeProvider);
    }
#pragma warning restore EF1001

    private sealed class FailAfterRecoveryMigration : AddAgentRecoveryState
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            base.Up(migrationBuilder);
            migrationBuilder.Sql("INSERT INTO intentionally_missing_recovery_table VALUES (1)");
        }
    }
}
