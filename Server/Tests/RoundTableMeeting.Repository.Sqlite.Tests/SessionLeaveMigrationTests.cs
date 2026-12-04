using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Repository.Sqlite.Repositories;

namespace RoundTableMeeting.Repository.Sqlite.Tests;

public sealed class SessionLeaveMigrationTests
{
    [Fact]
    public async Task PendingRequestSurvivesUpgradeAndCanOnlyBeClaimedByItsOriginalMembership()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync(ct);
        await using var db = new RoundTableMeetingDbContext(
            new DbContextOptionsBuilder<RoundTableMeetingDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync("20261203120833_PersistMeetingEventDeliveries", ct);

        var now = DateTimeOffset.UtcNow;
        var owner = UserAccount.Create("owner", "Owner");
        owner.InitializePasswordHash("test-hash");
        var meeting = Meeting.Create("退会迁移", null, owner.ID, now);
        var target = MeetingParticipant.CreateAgent(meeting.ID, "待退出", now);
        var observer = MeetingParticipant.CreateAgent(meeting.ID, "旁观者", now);
        target.RequestAgentAction("leave");
        db.AddRange(owner, meeting, target, observer);
        await db.SaveChangesAsync(ct);

        await db.Database.MigrateAsync(ct);
        var inbox = new SessionInboxRepository(db);
        var first = await inbox.PendingLeaveAsync(meeting.ID, target.ID, target.RemovalEpoch, ct);
        Assert.NotNull(first);
        Assert.Equal(target.AgentRequestId, first.RequestId);
        Assert.Contains("leave", first.Guide);
        Assert.Equal(first.ID, (await inbox.PendingLeaveAsync(meeting.ID, target.ID, target.RemovalEpoch, ct))?.ID);
        Assert.Null(await inbox.PendingLeaveAsync(meeting.ID, observer.ID, observer.RemovalEpoch, ct));
        Assert.Null(await inbox.PendingLeaveAsync(meeting.ID, target.ID, target.RemovalEpoch + 1, ct));
        Assert.Single(await db.Set<SessionLeaveDelivery>().ToArrayAsync(ct));
    }

    [Fact]
    public async Task UpgradeWithdrawsOnlyOptionalMessagesBeforeDirectedModeBoundary()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync(ct);
        await using var db = new RoundTableMeetingDbContext(
            new DbContextOptionsBuilder<RoundTableMeetingDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync("20261203140617_PersistWebMemberState", ct);
        var now = DateTimeOffset.UtcNow;
        var owner = UserAccount.Create("owner", "Owner");
        owner.InitializePasswordHash("test-hash");
        var meeting = Meeting.Create("模式边界", null, owner.ID, now);
        var agent = MeetingParticipant.CreateAgent(meeting.ID, "目标", now);
        var messages = new[] { 1, 2, 4 }.Select(sequence => MeetingMessage.CreateSystem(meeting.ID, sequence, "会议",
            "升级样本", Guid.NewGuid(), now)).ToArray();
        db.AddRange(owner, meeting, agent, MeetingDiscussionChange.Create(meeting.ID, 3, false));
        db.AddRange(messages);
        await db.SaveChangesAsync(ct);
        for (var i = 0; i < messages.Length; ++i)
        {
            var purpose = i == 1 ? "ActionRequired" : "OptionalResponse";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO SessionInboxEntries(ID, MeetingId, ParticipantId, RemovalEpoch, MessageId, Purpose, Guide, Completed)
                VALUES ({Guid.NewGuid()}, {meeting.ID}, {agent.ID}, {agent.RemovalEpoch}, {messages[i].ID}, {purpose}, 'guide', 0)
                """, ct);
        }
        await db.Database.MigrateAsync(ct);
        var values = await db.Set<SessionInboxEntry>().ToDictionaryAsync(e => e.MessageId, ct);
        Assert.True(values[messages[0].ID].Withdrawn && values[messages[0].ID].Completed);
        foreach (var message in messages.Skip(1))
        {
            Assert.False(values[message.ID].Withdrawn);
            Assert.False(values[message.ID].Completed);
        }
    }
}
