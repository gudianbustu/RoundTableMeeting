using Microsoft.Extensions.DependencyInjection;
using static RoundTableMeeting.IntegrationTests.MeetingHttpTestHelpers;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.AgentCollaboration;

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
        var tracker = factory.Services.GetRequiredService<AgentActivityTracker>();
        var participant = Guid.NewGuid();
        await tracker.EnterBaselineAsync(meeting.MeetingId, participant, cancellationToken: ct);
        var activity = Assert.Single(tracker.GetSnapshot(meeting.MeetingId, participant));
        int Count(Guid room) => factory.Scene.Notices.Count(notice => notice.Room == room && notice.Kind == "agent.activity");
        var gate = factory.Services.GetRequiredService<IMeetingRealtimeGate>();
        var notifier = factory.Services.GetRequiredService<IAgentActivityNotifier>();
        var before = Count(meeting.MeetingId);
        await notifier.NotifyAsync(activity, notifyPresence: true, cancellationToken: ct);
        Assert.Equal(before + 1, Count(meeting.MeetingId));
        Assert.Equal(activity, Assert.Single(tracker.GetSnapshot(meeting.MeetingId, participant)));
        using var closing = await gate.AcquireExclusiveCloseAsync(meeting.MeetingId, TimeSpan.FromSeconds(5), ct);
        Assert.NotNull(closing);
        await notifier.NotifyAsync(activity, notifyPresence: true, cancellationToken: ct);
        Assert.Equal(before + 1, Count(meeting.MeetingId));
        await notifier.NotifyAsync(activity with { MeetingId = other.MeetingId }, notifyPresence: true, cancellationToken: ct);
        Assert.Equal(1, Count(other.MeetingId));
    }
}
