using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;
using RoundTableMeeting.Scenes;
using static RoundTableMeeting.IntegrationTests.MeetingHttpTestHelpers;

namespace RoundTableMeeting.IntegrationTests;

public sealed class SceneWithdrawalTests(TestApplicationFactory factory) : IClassFixture<TestApplicationFactory>
{
    private async Task<SceneDelivery> CreateActionAsync(RoundTableMeetingDbContext db, string name, CancellationToken ct)
    {
        using var client = factory.CreateClient();
        await LoginAsync(client, "alice", "test-password-alice");
        var (room, _) = await CreateMeetingAsync(client, name);
        var scene = await db.Set<RoomScene>().SingleAsync(s => s.MeetingId == room, ct);
        var agent = MeetingParticipant.CreateAgent(room, "棋手", DateTimeOffset.UtcNow);
        db.Add(agent);
        await db.SaveChangesAsync(ct);
        return new(Guid.NewGuid(), room, scene.Generation, agent.ID, agent.RemovalEpoch,
            SceneDeliveryPurpose.ActionRequired, "轮到你走棋");
    }

    private static SceneDelivery Withdraw(SceneDelivery action) => action with
    {
        Id = Guid.NewGuid(), WithdrawActionId = action.Id, Purpose = SceneDeliveryPurpose.Notification,
        Guide = "撤回记录不应进入收件箱"
    };

    [Fact]
    public async Task RepeatedWithdrawalCompletesOnlyTheOriginalActionWithoutAddingAMessage()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
        var inbox = scope.ServiceProvider.GetRequiredService<SceneInbox>();
        var repository = scope.ServiceProvider.GetRequiredService<ISessionInboxRepository>();
        var action = await CreateActionAsync(db, "撤回再投", ct);
        var replacement = action with { Id = Guid.NewGuid(), Guide = "请答复求和" };
        await inbox.Receive("meeting", action, ct);
        var withdrawal = Withdraw(action);
        await inbox.Receive("meeting", withdrawal, ct);
        await inbox.Receive("meeting", replacement, ct);
        await inbox.Receive("meeting", withdrawal, ct);
        await inbox.Receive("meeting", action, ct);

        var rows = await db.Set<SessionInboxEntry>().AsNoTracking().Where(e => e.MeetingId == action.Room).ToArrayAsync(ct);
        Assert.Equal(2, rows.Length);
        var original = Assert.Single(rows, e => e.ID == action.Id);
        Assert.True(original.Completed && original.Withdrawn);
        var pending = await repository.PendingAsync(action.Room, action.Recipient, action.Epoch, rows.Length, ct);
        Assert.Equal(replacement.Id, Assert.Single(pending).EventId);
    }

    [Fact]
    public async Task NotificationsCompletedActionsAndUnknownEventsCannotBeWithdrawn()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
        var inbox = scope.ServiceProvider.GetRequiredService<SceneInbox>();
        var repository = scope.ServiceProvider.GetRequiredService<ISessionInboxRepository>();
        var action = await CreateActionAsync(db, "区分通知与待办", ct);
        var notice = action with { Id = Guid.NewGuid(), Purpose = SceneDeliveryPurpose.Notification, Guide = "对局开始" };
        await inbox.Receive("meeting", action, ct);
        await inbox.Receive("meeting", notice, ct);
        await repository.CompleteAsync(action.Room, action.Recipient, action.Epoch, [action.Id], ct);
        await inbox.Receive("meeting", Withdraw(action), ct);
        await inbox.Receive("meeting", Withdraw(notice), ct);
        await inbox.Receive("meeting", Withdraw(action) with { WithdrawActionId = Guid.NewGuid() }, ct);

        var rows = await db.Set<SessionInboxEntry>().AsNoTracking().Where(e => e.MeetingId == action.Room).ToArrayAsync(ct);
        Assert.Equal(2, rows.Length);
        Assert.All(rows, e => Assert.False(e.Withdrawn));
        Assert.True(Assert.Single(rows, e => e.ID == action.Id).Completed);
        Assert.False(Assert.Single(rows, e => e.ID == notice.Id).Completed);
    }

    [Fact]
    public async Task OnlyTheActiveExtensionAndOriginalRoomGenerationMemberAndEpochCanWithdraw()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
        var inbox = scope.ServiceProvider.GetRequiredService<SceneInbox>();
        var action = await CreateActionAsync(db, "原房间", ct);
        var otherRoom = await CreateActionAsync(db, "其他房间", ct);
        var otherMember = MeetingParticipant.CreateAgent(action.Room, "对手", DateTimeOffset.UtcNow);
        db.Add(otherMember);
        await db.SaveChangesAsync(ct);
        await inbox.Receive("meeting", action, ct);
        await inbox.Receive("other", Withdraw(action), ct);
        await inbox.Receive("meeting", Withdraw(otherRoom) with { WithdrawActionId = action.Id }, ct);
        await inbox.Receive("meeting", Withdraw(action) with { Recipient = otherMember.ID }, ct);

        // 同一扩展重新进入房间后，旧代次不能发撤回，新代次不能碰旧待办。
        var scene = await db.Set<RoomScene>().AsTracking().SingleAsync(s => s.MeetingId == action.Room, ct);
        scene.Generation = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        await inbox.Receive("meeting", Withdraw(action), ct);
        await inbox.Receive("meeting", Withdraw(action) with { Generation = scene.Generation }, ct);

        var current = action with { Id = Guid.NewGuid(), Generation = scene.Generation };
        await inbox.Receive("meeting", current, ct);
        var agent = await db.MeetingParticipants.AsTracking().SingleAsync(m => m.ID == action.Recipient, ct);
        agent.Leave();
        agent.Rejoin();
        await db.SaveChangesAsync(ct);
        await inbox.Receive("meeting", Withdraw(current), ct);
        await inbox.Receive("meeting", Withdraw(current) with { Epoch = agent.RemovalEpoch }, ct);

        var rows = await db.Set<SessionInboxEntry>().AsNoTracking()
            .Where(e => e.MeetingId == action.Room || e.MeetingId == otherRoom.Room).ToArrayAsync(ct);
        Assert.Equal(2, rows.Length);
        Assert.All(rows, e => Assert.False(e.Completed || e.Withdrawn));
    }
}
