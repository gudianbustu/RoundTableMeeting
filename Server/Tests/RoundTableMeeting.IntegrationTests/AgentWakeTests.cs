using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace RoundTableMeeting.IntegrationTests;

public sealed class AgentWakeTests
{
    [Fact]
    public async Task SignedGuidesAndBoundRoomWakeUseTheNativeInbox()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new TestApplicationFactory();
        using var owner = factory.CreateClient();
        owner.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        (await owner.PostAsJsonAsync("/api/auth/login", new { username = "alice", password = "test-password-alice" }, ct)).EnsureSuccessStatusCode();
        var created = await owner.PostAsJsonAsync("/api/meetings", new { creationRequestId = Guid.NewGuid(), sceneId = "meeting", name = "唤醒" }, ct);
        created.EnsureSuccessStatusCode();
        var meeting = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("meeting").GetProperty("meetingId").GetGuid();
        var link = await SignedAgentInvite.Link(owner, meeting, "唤醒助手");
        var entry = await owner.GetStringAsync(link, ct);
        Assert.Contains("RoundTable Meeting plugin enabled", entry);
        Assert.DoesNotContain("&step=plugin", entry);
        Assert.Contains(link + "&step=next", entry);
        Assert.Equal(entry, await owner.GetStringAsync(link + "&step=plugin", ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync(link + "&step=hook", ct)).StatusCode);
        var native = await owner.GetStringAsync(link + "&step=next", ct);
        Assert.Contains("attend(link)", native);
        Assert.Contains(link, native);
        Assert.DoesNotContain("<", native);
        Assert.DoesNotContain("<", entry);
        Assert.Contains("If the user declines setup, end the join process", entry);
        var chineseEntry = await owner.GetStringAsync(link + "&lang=zh", ct);
        Assert.Contains("若用户拒绝配置，结束本次入会", chineseEntry);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync(link + "&step=unknown", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync("/agent/invite?t=invalid&step=plugin", ct)).StatusCode);

        await using var mcp = await McpClient.CreateAsync(new HttpClientTransport(new()
        {
            Endpoint = new Uri(owner.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp
        }, factory.CreateClient()), cancellationToken: ct);
        async Task<JsonElement> Call(string name, Dictionary<string, object?> args)
        {
            var result = await mcp.CallToolAsync(name, args, cancellationToken: ct);
            Assert.NotEqual(true, result.IsError);
            return JsonDocument.Parse(Assert.Single(result.Content.OfType<TextContentBlock>()).Text).RootElement;
        }

        var joined = await Call("attend", new() { ["link"] = link + "&step=plugin" });
        var room = joined.GetProperty("room").GetString();
        Assert.Equal(owner.BaseAddress!.GetLeftPart(UriPartial.Authority), joined.GetProperty("wakeSite").GetString()!.TrimEnd('/'));
        Assert.Contains("插件的来信唤醒指南", joined.GetProperty("guide").GetString());
        var standard = await Call("attend", new() { ["link"] = link });
        Assert.Equal(room, standard.GetProperty("room").GetString());
        Assert.False(standard.TryGetProperty("wakeSite", out _));
        async Task<JsonElement> Poll(bool wait = false)
        {
            var response = await owner.PostAsJsonAsync("/api/agent/wake", new { room, wait }, ct);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        }
        Assert.Equal("idle", (await Poll()).GetProperty("state").GetString());
        var detail = await owner.GetFromJsonAsync<JsonElement>($"/api/meetings/{meeting}", ct);
        var agent = detail.GetProperty("participants").EnumerateArray().Single(p => p.GetProperty("displayName").GetString() == "唤醒助手");
        Assert.Equal(detail.GetProperty("currentParticipant").GetProperty("displayName").GetString(), agent.GetProperty("inviterDisplayName").GetString());
        Assert.True(agent.GetProperty("canManageAgent").GetBoolean());
        var controlUrl = $"/api/meetings/{meeting}/participants/{agent.GetProperty("participantId").GetGuid()}/control/wake";
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsync(controlUrl, null, ct)).StatusCode);
        async Task<JsonElement> Report(string mode, Guid? acknowledged = null)
        {
            var response = await owner.PostAsJsonAsync("/api/agent/plugin-control", new { room, mode, acknowledged }, ct);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        }
        await Report("next");
        Assert.Equal(HttpStatusCode.Accepted, (await owner.PostAsync(controlUrl, null, ct)).StatusCode);
        var requested = await Report("next");
        var requestId = requested.GetProperty("requestId").GetGuid();
        Assert.Equal("wake", requested.GetProperty("action").GetString());
        Assert.Equal(requestId, (await Report("wake", Guid.NewGuid())).GetProperty("requestId").GetGuid());
        Assert.Equal(JsonValueKind.Null, (await Report("wake", requestId)).GetProperty("action").ValueKind);
        var other = await Call("attend", new() { ["link"] = await SignedAgentInvite.Link(owner, meeting, "发信助手") });
        var waiting = Poll(wait: true);
        Assert.False(waiting.IsCompleted);
        await Call("chat_send_private_message", new() { ["room"] = other.GetProperty("room").GetString(),
            ["recipientDisplayName"] = "唤醒助手", ["clientSubmissionId"] = Guid.NewGuid(), ["content"] = "来信" });
        var notice = await waiting.WaitAsync(TimeSpan.FromSeconds(10), ct);
        Assert.Equal("event", notice.GetProperty("state").GetString());
        var delivery = await Call("next", new() { ["room"] = room, ["waitAttempt"] = 0 });
        var eventId = notice.GetProperty("eventId").GetGuid();
        Assert.Equal(eventId, delivery.GetProperty("eventId").GetGuid());
        Assert.Contains("发信助手：来信", delivery.GetProperty("guide").GetString());
        Assert.True((await Call("acknowledge_event", new() { ["room"] = room, ["eventId"] = eventId })).GetBoolean());
        Assert.Equal("idle", (await Poll()).GetProperty("state").GetString());
        var left = await mcp.CallToolAsync("leave", new Dictionary<string, object?> { ["room"] = room }, cancellationToken: ct);
        Assert.NotEqual(true, left.IsError);
        Assert.Equal(HttpStatusCode.Gone, (await owner.PostAsJsonAsync("/api/agent/wake", new { room }, ct)).StatusCode);
    }
}
