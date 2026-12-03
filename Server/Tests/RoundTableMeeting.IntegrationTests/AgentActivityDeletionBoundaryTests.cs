using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static RoundTableMeeting.IntegrationTests.MeetingHttpTestHelpers;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.AgentCollaboration;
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
        var hub = new ActivityCaptureHub();
        var notifier = new AgentActivityNotifier(hub, factory.Services.GetRequiredService<IServiceScopeFactory>(), gate,
            NullLogger<AgentActivityNotifier>.Instance);
        await notifier.NotifyAsync(activity, notifyPresence: true, cancellationToken: ct);
        Assert.Equal(2, hub.Proxy.Messages.Count);
        Assert.Equal("agentActivityChangedV1", hub.Proxy.Messages[0].Method);
        hub.Proxy.FailNext = true;
        await notifier.NotifyAsync(activity, notifyPresence: true, cancellationToken: ct);
        Assert.Equal(2, hub.Proxy.Messages.Count);
        Assert.Equal(activity, await activityService.FindAsync(meeting.MeetingId, activity.ParticipantId, ct));
        using var closing = await gate.AcquireExclusiveCloseAsync(meeting.MeetingId, TimeSpan.FromSeconds(5), ct);
        Assert.NotNull(closing);
        await notifier.NotifyAsync(activity, notifyPresence: true, cancellationToken: ct);
        Assert.Equal(2, hub.Proxy.Messages.Count);
        await notifier.NotifyAsync(activity with { MeetingId = other.MeetingId }, notifyPresence: true, cancellationToken: ct);
        Assert.Equal(4, hub.Proxy.Messages.Count);
    }

    private sealed class ActivityCaptureHub : IHubContext<MeetingChatHub>
    {
        public ActivityCaptureProxy Proxy { get; } = new();
        public IHubClients Clients => new ActivityCaptureClients(Proxy);
        public IGroupManager Groups => throw new NotSupportedException();
    }

    private sealed class ActivityCaptureClients(IClientProxy proxy) : IHubClients
    {
        public IClientProxy All => proxy;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => proxy;
        public IClientProxy Client(string connectionId) => proxy;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => proxy;
        public IClientProxy Group(string groupName) => proxy;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => proxy;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => proxy;
        public IClientProxy User(string userId) => proxy;
        public IClientProxy Users(IReadOnlyList<string> userIds) => proxy;
    }
}
