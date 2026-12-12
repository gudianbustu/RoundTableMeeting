using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.IntegrationTests;

public sealed class LeaveEventTests
{
    [Fact]
    public async Task PluginHeartbeatPreservesPendingControlWithoutWakingTheInbox()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new TestApplicationFactory();
        using var owner = factory.CreateClient();
        await MeetingHttpTestHelpers.LoginAsync(owner, "alice", "test-password-alice");
        var meeting = await MeetingHttpTestHelpers.CreateMeetingAsync(owner, "插件心跳");
        await using var host = await McpClient.CreateAsync(new HttpClientTransport(new()
        {
            Endpoint = new Uri(owner.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp
        }, factory.CreateClient()), cancellationToken: ct);
        var admission = await host.CallToolAsync("attend", await SignedAgentInvite.Args(owner, meeting.MeetingId, "助手"), cancellationToken: ct);
        using var result = JsonDocument.Parse(Assert.Single(admission.Content.OfType<TextContentBlock>()).Text);
        var room = result.RootElement.GetProperty("room").GetString();
        var member = result.RootElement.GetProperty("participantId").GetGuid();
        async Task<JsonElement> Report(string mode, Guid? acknowledged = null)
        {
            using var response = await owner.PostAsJsonAsync("/api/agent/plugin-control", new { room, mode, acknowledged }, ct);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        }

        var wakeups = 0;
        factory.Services.GetRequiredService<RoundTableMeeting.Domain.Repositories.CommittedNotifications>()
            .MemberChanged += id => { if (id == member) Interlocked.Increment(ref wakeups); };
        await Report("wake");
        Assert.Equal(1, wakeups);
        owner.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        using var control = await owner.PostAsync($"/api/meetings/{meeting.MeetingId}/participants/{member}/control/next", null, ct);
        Assert.Equal(HttpStatusCode.Accepted, control.StatusCode);
        Assert.Equal(2, wakeups);
        var pending = await Report("wake");
        var request = pending.GetProperty("requestId").GetGuid();
        Assert.Equal("next", pending.GetProperty("action").GetString());
        Assert.Equal(request, (await Report("next", Guid.NewGuid())).GetProperty("requestId").GetGuid());
        Assert.Equal(2, wakeups);
        Assert.Equal("next", (await Report("next", request)).GetProperty("mode").GetString());
        Assert.Equal(3, wakeups);
    }

    [Fact]
    public async Task AuthorizedRequestPreemptsMessagesAndOldRoomCannotReachNewMembership()
    {
        using var factory = new TestApplicationFactory();
        using var owner = factory.CreateClient();
        using var observer = factory.CreateClient();
        var ct = TestContext.Current.CancellationToken;
        async Task Login(HttpClient client, string user)
        {
            client.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
            using var login = await client.PostAsJsonAsync("/api/auth/login", new { username = user, password = "test-password-" + user }, ct);
            login.EnsureSuccessStatusCode();
        }
        await Login(owner, "alice");
        await Login(observer, "bob");
        using var created = await owner.PostAsJsonAsync("/api/meetings", new { name = "退会投递", sceneId = "meeting", creationRequestId = Guid.NewGuid() }, ct);
        created.EnsureSuccessStatusCode();
        var details = await created.Content.ReadFromJsonAsync<JsonElement>(ct);
        var meetingId = details.GetProperty("meeting").GetProperty("meetingId").GetGuid();
        using var join = await observer.PostAsJsonAsync("/api/meetings/join", new { meetingCode = details.GetProperty("invitation").GetProperty("meetingCode").GetString(), displayName = "Bob" }, ct);
        join.EnsureSuccessStatusCode();
        await using var host = await McpClient.CreateAsync(new HttpClientTransport(new()
        {
            Endpoint = new Uri(owner.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp
        }, factory.CreateClient()), cancellationToken: ct);
        async Task<string> Call(string tool, Dictionary<string, object?> args, bool expectError = false)
        {
            var response = await host.CallToolAsync(tool, args, cancellationToken: ct);
            var text = Assert.Single(response.Content.OfType<TextContentBlock>()).Text;
            Assert.True((response.IsError == true) == expectError, text);
            return text;
        }
        var invitation = await SignedAgentInvite.Args(owner, meetingId, "测试助手");
        async Task<string> Attend() => JsonDocument.Parse(await Call("attend", invitation)).RootElement.GetProperty("room").GetString()!;
        var room = await Attend();
        var members = await owner.GetFromJsonAsync<JsonElement>($"/api/meetings/{meetingId}", ct);
        var target = members.GetProperty("participants").EnumerateArray().Single(p => p.GetProperty("displayName").GetString() == "测试助手").GetProperty("participantId").GetGuid();
        async Task<JsonElement> AgentActions(HttpClient viewer)
        {
            var roster = await viewer.GetFromJsonAsync<JsonElement>($"/api/rooms/{meetingId}/scene/members", ct);
            return roster.GetProperty("members").EnumerateArray().Single(member => member.GetProperty("participantId").GetGuid() == target);
        }
        var managed = await AgentActions(owner);
        Assert.True(managed.GetProperty("online").GetBoolean());
        Assert.True(managed.GetProperty("canLeave").GetBoolean());
        Assert.False(managed.GetProperty("canReplace").GetBoolean());
        Assert.False((await AgentActions(observer)).GetProperty("canRemove").GetBoolean());
        var url = $"/api/meetings/{meetingId}/participants/{target}/control/leave";
        using var forbidden = await observer.PostAsync(url, null, ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        async Task<JsonElement> RequestLeave()
        {
            using var response = await owner.PostAsync(url, null, ct);
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        }
        async Task<JsonElement> Next() => JsonDocument.Parse(await Call("next", new() { ["room"] = room, ["waitAttempt"] = 0 })).RootElement;
        var pending = await RequestLeave();
        Assert.False((await AgentActions(owner)).GetProperty("canLeave").GetBoolean());
        Guid storedEventId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
            var saved = await db.Set<SessionLeaveDelivery>().SingleAsync(x => x.MeetingId == meetingId, ct);
            Assert.Equal(target, saved.ParticipantId);
            storedEventId = saved.ID;
            Assert.NotEqual(Guid.Empty, pending.GetProperty("eventId").GetGuid());
        }
        var waiting = Next();
        Assert.Equal("ShowRequestPending", pending.GetProperty("type").GetString());
        Assert.Equal(target, pending.GetProperty("payload").GetProperty("participantId").GetGuid());
        var outsiderView = await observer.GetFromJsonAsync<JsonElement>($"/api/meetings/{meetingId}", ct);
        var observedAgent = outsiderView.GetProperty("participants").EnumerateArray().Single(p => p.GetProperty("participantId").GetGuid() == target);
        Assert.False(observedAgent.TryGetProperty("agentRequest", out var action) && action.ValueKind == JsonValueKind.String);
        var notification = await waiting.WaitAsync(TimeSpan.FromSeconds(8), ct);
        Assert.Equal("leave_requested", notification.GetProperty("state").GetString());
        Assert.Equal("SessionPromptDelivery", notification.GetProperty("type").GetString());
        Assert.Equal("ActionRequired", notification.GetProperty("purpose").GetString());
        var eventId = notification.GetProperty("eventId").GetGuid();
        Assert.Equal(storedEventId, eventId);
        Assert.NotEqual(pending.GetProperty("eventId").GetGuid(), eventId);
        Assert.Equal(pending.GetProperty("eventId").GetGuid(), (await RequestLeave()).GetProperty("eventId").GetGuid());
        using var message = await owner.PostAsJsonAsync($"/api/rooms/{meetingId}/chat/send", new
        {
            submissionId = Guid.NewGuid(), recipient = target, content = "尚未领取的私聊"
        }, ct);
        message.EnsureSuccessStatusCode();
        Assert.Equal(eventId, (await Next()).GetProperty("eventId").GetGuid());
        Assert.Equal("left", await Call("leave", new() { ["room"] = room }));
        Assert.Equal("left", await Call("leave", new() { ["room"] = room }));
        Assert.Equal("room_error", (await Next()).GetProperty("state").GetString());
        var newRoom = await Attend();
        Assert.NotEqual(room, newRoom);
        Assert.Equal("room_error", (await Next()).GetProperty("state").GetString());
        await Call("chat_send_public_message", new() { ["room"] = room, ["content"] = "旧句柄", ["clientSubmissionId"] = Guid.NewGuid() }, expectError: true);
        // 新绑定等待时主动退会，正在等待的 next 应尽快退出。
        var activeWait = Call("next", new() { ["room"] = newRoom, ["waitAttempt"] = 0 });
        Assert.Equal("left", await Call("leave", new() { ["room"] = newRoom }));
        Assert.Equal("room_error", JsonDocument.Parse(await activeWait.WaitAsync(TimeSpan.FromSeconds(8), ct)).RootElement.GetProperty("state").GetString());
    }
}
