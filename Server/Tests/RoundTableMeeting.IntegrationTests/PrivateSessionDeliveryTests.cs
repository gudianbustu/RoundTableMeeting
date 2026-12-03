using System.Net.Http.Json;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace RoundTableMeeting.IntegrationTests;

public sealed class PrivateSessionDeliveryTests
{
    [Fact]
    public async Task RecipientRedeliveryIsStableAndThirdPartyMentionDoesNotChangeAudience()
    {
        using var factory = new TestApplicationFactory();
        using var web = factory.CreateClient();
        web.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        var ct = TestContext.Current.CancellationToken;
        using var login = await web.PostAsJsonAsync("/api/auth/login", new { username = "alice", password = "test-password-alice" }, ct);
        login.EnsureSuccessStatusCode();
        using var created = await web.PostAsJsonAsync("/api/meetings", new { creationRequestId = Guid.NewGuid(), name = "私聊投递" }, ct);
        created.EnsureSuccessStatusCode();
        var meetingId = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("meeting").GetProperty("meetingId").GetGuid();
        await using var host = await McpClient.CreateAsync(new HttpClientTransport(new()
        {
            Endpoint = new Uri(web.BaseAddress!, "/mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["X-RoundTable-Mode"] = "rooms" }
        }, factory.CreateClient()), cancellationToken: ct);
        async Task<JsonElement> Call(string name, Dictionary<string, object?> args)
        {
            var result = await host.CallToolAsync(name, args, cancellationToken: ct);
            var text = Assert.Single(result.Content.OfType<TextContentBlock>()).Text;
            Assert.False(result.IsError == true, text);
            return JsonSerializer.Deserialize<JsonElement>(text);
        }
        async Task<string> Join(string name) =>
            (await Call("attend", await SignedAgentInvite.Args(web, meetingId, name))).GetProperty("room").GetString()!;
        Task<JsonElement> Next(string room) => Call("next", new() { ["room"] = room, ["waitAttempt"] = 0 });

        var recipientRoom = await Join("乙");
        var otherRoom = await Join("丙");
        var workspace = await web.GetFromJsonAsync<JsonElement>($"/api/meetings/{meetingId}", ct);
        var recipientId = workspace.GetProperty("participants").EnumerateArray()
            .Single(p => p.GetProperty("displayName").GetString() == "乙").GetProperty("participantId").GetGuid();
        var url = $"/api/meetings/{meetingId}/messages";
        using var privatePost = await web.PostAsJsonAsync(url, new { visibility = "private", recipientParticipantId = recipientId,
            content = "@丙 私聊内引用", clientSubmissionId = Guid.NewGuid() }, ct);
        privatePost.EnsureSuccessStatusCode();
        using var publicPost = await web.PostAsJsonAsync(url, new { visibility = "public", content = "@丙 公屏点名", clientSubmissionId = Guid.NewGuid() }, ct);
        publicPost.EnsureSuccessStatusCode();
        var delivery = await Next(recipientRoom);
        var eventId = delivery.GetProperty("eventId").GetGuid();
        Assert.NotEqual(Guid.Empty, eventId);
        Assert.Equal("SessionPromptDelivery", delivery.GetProperty("type").GetString());
        Assert.False(string.IsNullOrWhiteSpace(delivery.GetProperty("guide").GetString()));
        Assert.Equal("@丙 私聊内引用", delivery.GetProperty("message").GetProperty("content").GetString());
        Assert.Equal("private", delivery.GetProperty("message").GetProperty("visibility").GetString());
        Assert.Equal(eventId, (await Next(recipientRoom)).GetProperty("eventId").GetGuid());
        Assert.Equal("@丙 公屏点名", (await Next(otherRoom)).GetProperty("message").GetProperty("content").GetString());
    }
}
