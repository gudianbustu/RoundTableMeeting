using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Repository.Sqlite.Database;
using static RoundTableMeeting.IntegrationTests.MeetingHttpTestHelpers;

namespace RoundTableMeeting.IntegrationTests;

public sealed class WebEventSubscriptionTests
{
    [Fact]
    public async Task ReconnectRetainsUnacknowledgedEventAndFencesLateAcknowledgements()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new TestApplicationFactory();
        using var browser = CreateBrowserClient(factory);
        await LoginAsync(browser, "alice", "test-password-alice");
        var meeting = await CreateMeetingAsync(browser, "订阅恢复");
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
        var member = await db.MeetingParticipants.SingleAsync(p => p.MeetingId == meeting.MeetingId, ct);
        var web = scope.ServiceProvider.GetRequiredService<IEventBus>().Web;
        var first = new WebEventBinding(meeting.MeetingId, member.ID, Guid.NewGuid(), "initial");
        var other = first with { SubscriptionId = Guid.NewGuid(), ConnectionId = "other-tab" };
        Assert.True(await web.RegisterAsync(first, null, ct));
        Assert.True(await web.RegisterAsync(other, null, ct));
        await PostHumanMessageAsync(browser, meeting.MeetingId, "first");
        await PostHumanMessageAsync(browser, meeting.MeetingId, "second");
        var pending = Assert.IsType<WebEventReference>(await web.NextAsync(first, ct));
        Assert.Equal("AppendPublicMessage", pending.Type);
        Assert.False(await web.AcknowledgeAsync(other, pending.EventId, ct));
        Assert.Equal(pending, await web.NextAsync(other, ct));
        Assert.True(await web.AcknowledgeAsync(other, pending.EventId, ct));
        var second = Assert.IsType<WebEventReference>(await web.NextAsync(other, ct));
        Assert.NotEqual(pending.EventId, second.EventId);
        Assert.False(await web.AcknowledgeAsync(first, second.EventId, ct));
        var resumed = first with { ConnectionId = "reconnected" };
        Assert.True(await web.RegisterAsync(resumed, first.ConnectionId, ct));
        Assert.False(await web.RegisterAsync(first, null, ct));
        Assert.Null(await web.NextAsync(first, ct));
        Assert.False(await web.AcknowledgeAsync(first, pending.EventId, ct));
        Assert.Equal(pending, await web.NextAsync(resumed, ct));
        Assert.True(await web.AcknowledgeAsync(resumed, pending.EventId, ct));
        Assert.True(await web.AcknowledgeAsync(resumed, pending.EventId, ct));
        Assert.Equal(second, await web.NextAsync(resumed, ct));
        Assert.False(await web.AcknowledgeAsync(resumed with { ReceiverId = Guid.NewGuid() }, second.EventId, ct));
        Assert.True(await web.AcknowledgeAsync(resumed, second.EventId, ct));
        Assert.Null(await web.NextAsync(resumed, ct));
        Assert.Equal(second, await web.NextAsync(other, ct));
    }
}
