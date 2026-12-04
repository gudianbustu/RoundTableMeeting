using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Repository.Sqlite.Database;
using Microsoft.Extensions.DependencyInjection;
using static RoundTableMeeting.IntegrationTests.MeetingHttpTestHelpers;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.RealtimeChat;

namespace RoundTableMeeting.IntegrationTests;

public sealed class AgentActivityDeletionBoundaryTests
{
    [Fact]
    public async Task ActivityPublicationIsSuppressedAfterDeletionGateWhileOtherMeetingsAndSnapshotsContinue()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new TestApplicationFactory();
        using var browser = factory.CreateClient();
        await LoginAsync(browser, "alice", "test-password-alice");
        var meeting = await CreateMeetingAsync(browser, "Closing");
        var other = await CreateMeetingAsync(browser, "Still open");
        using var client = factory.CreateClient();
        var session = await CurrentMcpTests.Initialize(client);
        var joined = await CurrentMcpTests.Call(client, session.Session, "join_meeting", new { link = await SignedAgentInvite.Link(browser, meeting.MeetingId, "Worker") });
        await using var scope = factory.Services.CreateAsyncScope();
        var activityService = scope.ServiceProvider.GetRequiredService<IAgentActivityService>();
        var activity = Assert.IsType<AgentActivityDto>(await activityService.FindAsync(meeting.MeetingId, joined.GetProperty("participantId").GetGuid(), ct));
        var gate = factory.Services.GetRequiredService<IMeetingRealtimeGate>();
        var notifier = factory.Services.GetRequiredService<IAgentActivityNotifier>();
        var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
        var targets = db.Set<WebEventTarget>().Where(target => target.StatePayload != null);
        var before = await targets.CountAsync(ct);
        await notifier.NotifyAsync(activity, notifyPresence: true, cancellationToken: ct);
        Assert.Equal(before + 2, await targets.CountAsync(ct));
        Assert.Equal(activity, await activityService.FindAsync(meeting.MeetingId, activity.ParticipantId, ct));
        using var closing = await gate.AcquireExclusiveCloseAsync(meeting.MeetingId, TimeSpan.FromSeconds(5), ct);
        Assert.NotNull(closing);
        await notifier.NotifyAsync(activity, notifyPresence: true, cancellationToken: ct);
        Assert.Equal(before + 2, await targets.CountAsync(ct));
        await notifier.NotifyAsync(activity with { MeetingId = other.MeetingId }, notifyPresence: true, cancellationToken: ct);
        Assert.Equal(before + 4, await targets.CountAsync(ct));
    }
}
