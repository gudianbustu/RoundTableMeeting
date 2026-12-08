using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.AgentCollaboration;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Repository.Sqlite.Repositories;

namespace RoundTableMeeting.Repository.Sqlite.Tests;

public sealed class AgentRecoveryMigrationTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-09-09T00:00:00Z");

    [Fact]
    public async Task AvatarColorUpgradePreservesSlotsAndDowngradeRestoresTriggers()
    {
        await using var sqlite = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await sqlite.OpenAsync(TestContext.Current.CancellationToken);
        await using var db = new RoundTableMeetingDbContext(new DbContextOptionsBuilder<RoundTableMeetingDbContext>().UseSqlite(sqlite).Options);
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
    public async Task RecoveryScanPagesDoNotSkipConnectionsWhenEarlierBatchesAreDisconnected()
    {
        await using var sqlite = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await sqlite.OpenAsync(TestContext.Current.CancellationToken);
        await using var db = new RoundTableMeetingDbContext(new DbContextOptionsBuilder<RoundTableMeetingDbContext>().UseSqlite(sqlite).Options);
        await SeedConnectedAgentAsync(db);
        var original = await db.AgentConnectionSessions.SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
        for (var index = 0; index < 104; index++)
        {
            var agent = MeetingParticipant.CreateAgent(original.MeetingId, "Batch" + index, Now);
            var connection = AgentConnectionSession.CreateActivating(original.MeetingId, agent.ID, "batch-binding-" + index,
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

    [Fact]
    public async Task TakeoverForwardReferenceIsAtomicAndReleasesTheActiveSlotBeforeReplacementInsert()
    {
        await using var sqlite = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await sqlite.OpenAsync(TestContext.Current.CancellationToken);
        await using var db = new RoundTableMeetingDbContext(new DbContextOptionsBuilder<RoundTableMeetingDbContext>().UseSqlite(sqlite).Options);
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
        var next = AgentConnectionSession.CreateActivating(old.MeetingId, old.ParticipantId, "takeover-binding", 2,
            new string('A', 64), Now);
        var operationId = Guid.NewGuid();
        await using (var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken))
        {
            Assert.True(await repository.SupersedeAsync(fence, next.ID, Now, TestContext.Current.CancellationToken));
            var cursor = await db.AgentContextCursors.SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
            cursor.AssignConnection(next, Now);
            db.Add(next);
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
        var connection = AgentConnectionSession.CreateActivating(meeting.ID, agent.ID, "binding", 1, new string('A', 64), Now);
        connection.Activate(1, Now, 300);
        var cursor = AgentContextCursor.Create(meeting.ID, agent.ID, Now);
        cursor.AssignConnection(connection, Now);
        db.AddRange(user, meeting, human, agent, connection, cursor);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        db.ChangeTracker.Clear();
        return agent.ID;
    }
}
