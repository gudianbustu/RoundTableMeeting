using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Tests;

public sealed class GroupMentionMigrationTests
{
    [Fact]
    public async Task UpgradeToLatestPreservesIndividualMention()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync(ct);
        await using var db = new RoundTableMeetingDbContext(
            new DbContextOptionsBuilder<RoundTableMeetingDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync("20261125024318_RecordParticipantRemovalEpoch", ct);

        var now = DateTimeOffset.UtcNow;
        var owner = UserAccount.Create("owner", "Owner");
        owner.InitializePasswordHash("test-hash");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO UserAccounts (ID, Username, NormalizedUsername, Nickname, PasswordHash)
            VALUES ({owner.ID}, {owner.Username}, {owner.NormalizedUsername}, {owner.Nickname}, {owner.PasswordHash})
            """, ct);
        var meeting = Meeting.Create("Migration", null, owner.ID, now);
        var sender = MeetingParticipant.CreateHuman(meeting.ID, owner.ID, "Owner", now);
        var recipient = MeetingParticipant.CreateAgent(meeting.ID, "Worker", now);
        await LegacyMeetingSeed.InsertAsync(db, meeting);
        await LegacyMeetingParticipantSeed.InsertAsync(db, sender);
        await LegacyMeetingParticipantSeed.InsertAsync(db, recipient);
        var message = MeetingMessage.CreateParticipant(meeting.ID, 1, sender.ID, MessageAuthorKind.Human,
            sender.DisplayName, "🙂 @Worker", Guid.NewGuid(), now);
        var mention = MessageMention.Create(meeting.ID, message.ID, recipient.ID, recipient.DisplayName, 3, 7);
        await LegacyMessageSeed.InsertAsync(db, message);
        await LegacyMessageSeed.InsertMentionAsync(db, mention);

        await db.Database.MigrateAsync(ct);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(ct));
        var actual = await db.MessageMentions.AsNoTracking().SingleAsync(ct);
        Assert.Equal(mention.ID, actual.ID);
        Assert.Equal(meeting.ID, actual.MeetingId);
        Assert.Equal(message.ID, actual.MessageId);
        Assert.Equal(recipient.ID, actual.TargetParticipantId);
        Assert.Equal(recipient.DisplayName, actual.TargetDisplayName);
        Assert.Equal(mention.StartOffset, actual.StartOffset);
        Assert.Equal(mention.Length, actual.Length);
        Assert.False(actual.IsGroup);
    }
}
