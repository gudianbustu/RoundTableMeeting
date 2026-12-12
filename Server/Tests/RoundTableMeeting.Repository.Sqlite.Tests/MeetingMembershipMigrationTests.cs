using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;
namespace RoundTableMeeting.Repository.Sqlite.Tests;

public sealed class MeetingMembershipMigrationTests
{
    private const string Previous = "20260911080309_AddMultiAgentCollaboration";

    [Fact]
    public async Task DowngradeRefusesToDiscardDurableLifecycleProof()
    {
        var path = Path.Combine(Path.GetTempPath(), "meeting-membership-guard-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            await using var db = new RoundTableMeetingDbContext(new DbContextOptionsBuilder<RoundTableMeetingDbContext>()
                .UseSqlite($"Data Source={path};Foreign Keys=True;Pooling=False").Options);
            await db.Database.MigrateAsync("20261015131414_AddMeetingMembershipLifecycle", cancellationToken: TestContext.Current.CancellationToken);
            var proof = MeetingLifecycleProof.Create(Guid.NewGuid(), new string('A', 64));
            db.Add(proof); await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            var error = await Assert.ThrowsAsync<SqliteException>(() => db.Database.MigrateAsync(Previous, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Contains("CK_PreserveLifecycleFacts", error.Message);
            Assert.True(await db.Set<MeetingLifecycleProof>().AnyAsync(p => p.ID == proof.ID, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Contains("20261015131414_AddMeetingMembershipLifecycle", await db.Database.GetAppliedMigrationsAsync(cancellationToken: TestContext.Current.CancellationToken));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpgradePreservesMembershipAndPurgesDeletedReceiptsAndMessages(bool deleting)
    {
        var path = Path.Combine(Path.GetTempPath(), "meeting-membership-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            await using var db = new RoundTableMeetingDbContext(new DbContextOptionsBuilder<RoundTableMeetingDbContext>()
                .UseSqlite($"Data Source={path};Foreign Keys=True;Pooling=False").Options);
            await db.Database.MigrateAsync(Previous, cancellationToken: TestContext.Current.CancellationToken);
            var now = DateTimeOffset.UtcNow;
            var user = UserAccount.Create("migration", "Migration"); user.InitializePasswordHash("test-hash");
            var meeting = Meeting.Create("Keep current intent", "Existing background", user.ID, now);
            if (deleting) meeting.BeginDeleting();
            db.Add(user);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            await LegacyMeetingSeed.InsertAsync(db, meeting);
            var participant = MeetingParticipant.CreateHuman(meeting.ID, user.ID, "Migration", now);
            await LegacyMeetingParticipantSeed.InsertAsync(db, participant);
            var message = MeetingMessage.CreateParticipant(meeting.ID, 1, participant.ID, MessageAuthorKind.Human, participant.DisplayName, "Exact old history", Guid.NewGuid(), now);
            var receipt = MeetingCreationReceipt.Create(user.ID, Guid.NewGuid(), Guid.NewGuid(), now);
            await LegacyMessageSeed.InsertAsync(db, message);
            // 以旧版表结构写入迁移前的回执。
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO MeetingCreationReceipts(ID, CreatorUserId, CreationRequestId, MeetingId, State, CreatedAtUtc, ExpiresAtUtc)
                VALUES ({receipt.ID}, {user.ID}, {receipt.CreationRequestId}, NULL, 'Deleted', {now}, {now.AddDays(-1)})
                """, TestContext.Current.CancellationToken);
            db.ChangeTracker.Clear();
            await db.Database.MigrateAsync(cancellationToken: TestContext.Current.CancellationToken);
            var migrated = await db.MeetingParticipants.SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(MeetingMembershipState.Joined, migrated.MembershipState);
            Assert.Equal(1, migrated.MembershipRevision);
            Assert.Equal(participant.ID, migrated.ID);
            Assert.Equal(deleting ? MeetingLifecycleState.Deleting : MeetingLifecycleState.Active, (await db.Meetings.SingleAsync(cancellationToken: TestContext.Current.CancellationToken)).LifecycleState);
            Assert.Equal(0, await db.Database.SqlQueryRaw<long>("SELECT count(*) AS Value FROM sqlite_schema WHERE name = 'MeetingMessages'").SingleAsync(TestContext.Current.CancellationToken));
            Assert.False(await db.MeetingCreationReceipts.AnyAsync(r => r.ID == receipt.ID, TestContext.Current.CancellationToken));
            Assert.Equal(0, await db.Database.SqlQueryRaw<long>("SELECT count(*) AS Value FROM pragma_foreign_key_check").SingleAsync(cancellationToken: TestContext.Current.CancellationToken));
        }
        finally { File.Delete(path); }
    }
}
