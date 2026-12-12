using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Repository.Sqlite.Repositories;

namespace RoundTableMeeting.Repository.Sqlite.Tests;

public sealed class SessionLeaveMigrationTests
{
    [Fact]
    public async Task SessionEventsFollowAcceptanceOrderEvenWhenIdsSortBackwards()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync(ct);
        await using var db = new RoundTableMeetingDbContext(
            new DbContextOptionsBuilder<RoundTableMeetingDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync(ct);
        var owner = UserAccount.Create("owner", "Owner");
        owner.InitializePasswordHash("test-hash");
        var now = DateTimeOffset.UtcNow;
        var meeting = Meeting.Create("事件顺序", null, owner.ID, now);
        var agent = MeetingParticipant.CreateAgent(meeting.ID, "棋手", now);
        var opening = new SessionInboxEntry(Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff"), agent, "Notification", "开局");
        var move = new SessionInboxEntry(Guid.Parse("00000000-0000-0000-0000-000000000001"), agent, "ActionRequired", "落子");
        db.AddRange(owner, meeting, agent, opening);
        await db.SaveChangesAsync(ct);
        db.Add(move);
        await db.SaveChangesAsync(ct);

        var inbox = new SessionInboxRepository(db);
        var page = await inbox.PendingAsync(meeting.ID, agent.ID, agent.RemovalEpoch, 1, ct);
        Assert.Equal(opening.ID, Assert.Single(page).EventId);
        await inbox.CompleteAsync(meeting.ID, agent.ID, agent.RemovalEpoch, [opening.ID], ct);
        Assert.Equal(move.ID, Assert.Single(await inbox.PendingAsync(meeting.ID, agent.ID, agent.RemovalEpoch, 1, ct)).EventId);
        Assert.Empty(await inbox.PendingAsync(meeting.ID, agent.ID, agent.RemovalEpoch + 1, 1, ct));
    }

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
        db.AddRange(owner, meeting);
        await db.SaveChangesAsync(ct);

        foreach (var participant in new[] { target, observer })
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO MeetingParticipants(ID,MeetingId,ParticipantType,DisplayName,NormalizedDisplayName,
                    JoinedAtUtc,MembershipState,MembershipRevision,HiddenFromHistory,RemovalEpoch,AgentRequest,AgentRequestId)
                VALUES ({participant.ID},{meeting.ID},'Agent',{participant.DisplayName},{participant.NormalizedDisplayName},
                    {now},'Joined',1,0,{participant.RemovalEpoch},{participant.AgentRequest},{participant.AgentRequestId})
                """, ct);
        }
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

}
