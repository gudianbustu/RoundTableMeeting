using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace RoundTableMeeting.IntegrationTests;

public sealed class SimpleMeetingTests
{
    [Fact]
    public async Task InvitationRecoversAcrossSessionsAndLeaseExpiryAndRepliesOnce()
    {
        using var original = new TestApplicationFactory();
        var clock = new ManualTimeProvider();
        using var factory = original.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<TimeProvider>();
            s.AddSingleton<TimeProvider>(clock);
        }));
        using var human = factory.CreateClient();
        human.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        using var login = await human.PostAsJsonAsync("/api/auth/login", new { username = "alice", password = "test-password-alice" }, cancellationToken: TestContext.Current.CancellationToken);
        login.EnsureSuccessStatusCode();
        using var create = await human.PostAsJsonAsync("/api/meetings", new { creationRequestId = Guid.NewGuid(), name = "Remote MCP" }, cancellationToken: TestContext.Current.CancellationToken);
        var meeting = await create.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        var id = meeting.GetProperty("meeting").GetProperty("meetingId").GetGuid();
        var code = meeting.GetProperty("invitation").GetProperty("meetingCode").GetString()!;
        var invitationKey = Guid.NewGuid().ToString("N");
        Task<McpClient> Host() => McpClient.CreateAsync(new HttpClientTransport(new()
        {
            Endpoint = new Uri(human.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string,string> { ["X-RoundTable-Mode"] = "rooms" }
        }, factory.CreateClient()));
        static async Task<string> Call(McpClient client, string name, Dictionary<string,object?>? args = null)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            var response = await client.CallToolAsync(name, args, cancellationToken: timeout.Token);
            var text = Assert.Single(response.Content.OfType<TextContentBlock>()).Text;
            Assert.False(response.IsError == true, text);
            return text;
        }

        await using var first = await Host();
        var invite = new Dictionary<string,object?> { ["meetingCode"] = code, ["displayName"] = "访客", ["invitationKey"] = invitationKey };
        Assert.True((await first.CallToolAsync("attend", invite, cancellationToken: TestContext.Current.CancellationToken)).IsError);
        invite["siteUrl"] = human.BaseAddress!.AbsoluteUri;
        var room = JsonDocument.Parse(await Call(first, "attend", invite)).RootElement.GetProperty("room").GetString()!;
        await using var other = await Host();
        invite["invitationKey"] = Guid.NewGuid().ToString("N");
        Assert.True((await other.CallToolAsync("attend", invite, cancellationToken: TestContext.Current.CancellationToken)).IsError);
        var workspace = await human.GetFromJsonAsync<JsonElement>($"/api/meetings/{id}", cancellationToken: TestContext.Current.CancellationToken);
        var agent = workspace.GetProperty("participants").EnumerateArray().Single(p => p.GetProperty("displayName").GetString() == "访客");
        var participantId = agent.GetProperty("participantId").GetGuid();
        Assert.True((await first.CallToolAsync("next", new Dictionary<string, object?> { ["rooms"] = new[] { room } }, cancellationToken: TestContext.Current.CancellationToken)).IsError);
        var invalidAttempt = new Dictionary<string, object?> { ["rooms"] = new[] { room }, ["waitAttempt"] = -1 };
        Assert.True((await first.CallToolAsync("next", invalidAttempt, cancellationToken: TestContext.Current.CancellationToken)).IsError);
        var idle = JsonDocument.Parse(await Call(first, "next", new() { ["rooms"] = new[] { room }, ["waitAttempt"] = 0 })
            .WaitAsync(TimeSpan.FromSeconds(29), TestContext.Current.CancellationToken)).RootElement;
        Assert.Equal("idle", idle.GetProperty("state").GetString());
        var attempt = idle.GetProperty("nextWaitAttempt").GetInt32();
        Assert.True(attempt > 0);
        var waiting = Call(first, "next", new() { ["rooms"] = new[] { room }, ["waitAttempt"] = attempt });
        using var post = await human.PostAsJsonAsync($"/api/meetings/{id}/messages", new { clientSubmissionId = Guid.NewGuid(),
            content = "收到请回", visibility = "private", recipientParticipantId = participantId }, cancellationToken: TestContext.Current.CancellationToken);
        post.EnsureSuccessStatusCode();
        var delivery = JsonDocument.Parse(await waiting).RootElement;
        Assert.True(delivery.GetProperty("nextWaitAttempt").GetInt32() > attempt);
        Assert.True(delivery.GetProperty("fromMeetingCreator").GetBoolean());
        var message = delivery.GetProperty("message").GetProperty("messageId").GetGuid();
        var retryArgs = new Dictionary<string, object?> { ["rooms"] = new[] { room }, ["waitAttempt"] = attempt };
        var retries = await Task.WhenAll(Call(first, "next", retryArgs), Call(first, "next", retryArgs));
        var retryAttempts = new HashSet<int>();
        foreach (var retry in retries)
        {
            var result = JsonDocument.Parse(retry).RootElement;
            Assert.Equal(message, result.GetProperty("message").GetProperty("messageId").GetGuid());
            var nextAttempt = result.GetProperty("nextWaitAttempt").GetInt32();
            Assert.True(nextAttempt > delivery.GetProperty("nextWaitAttempt").GetInt32());
            Assert.True(retryAttempts.Add(nextAttempt));
        }
        clock.Advance(TimeSpan.FromMinutes(11));
        await using var restored = await Host();
        Assert.Equal(message, JsonDocument.Parse(await Call(restored, "next", new() { ["waitAttempt"] = 0, ["rooms"] = new[] { room } })).RootElement.GetProperty("message").GetProperty("messageId").GetGuid());
        var reply = new Dictionary<string,object?> { ["room"] = room, ["messageId"] = message, ["content"] = "收到" };
        Assert.Equal("handled", await Call(restored, "reply", reply));
        Assert.Equal("handled", await Call(restored, "reply", reply));
        Assert.Equal("left", await Call(restored, "leave", new() { ["room"] = room }));
        Assert.Equal("left", await Call(restored, "leave", new() { ["room"] = room }));
        Assert.True((await first.CallToolAsync("next", cancellationToken: TestContext.Current.CancellationToken)).IsError);
        var history = await human.GetFromJsonAsync<JsonElement>($"/api/meetings/{id}/messages", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(history.GetProperty("items").EnumerateArray(), m => m.GetProperty("content").GetString() == "收到");
    }
    [Fact]
    public async Task SameHostReceivesAndRepliesAcrossIndependentRooms()
    {
        using var factory = new TestApplicationFactory();
        using var human = factory.CreateClient();
        human.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        using var login = await human.PostAsJsonAsync("/api/auth/login", new { username = "alice", password = "test-password-alice" }, cancellationToken: TestContext.Current.CancellationToken);
        login.EnsureSuccessStatusCode();
        Task<McpClient> Host() => McpClient.CreateAsync(new HttpClientTransport(new()
        {
            Endpoint = new Uri(human.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["X-RoundTable-Mode"] = "rooms" }
        }, factory.CreateClient()));
        await using var host = await Host();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        async Task<string> Call(McpClient client, string name, Dictionary<string, object?> args)
        {
            var result = await client.CallToolAsync(name, args, cancellationToken: timeout.Token);
            var text = Assert.Single(result.Content.OfType<TextContentBlock>()).Text;
            Assert.False(result.IsError == true, text);
            return text;
        }
        async Task<(Guid Id, string Room, Guid Member, string Code)> Join(string name)
        {
            using var create = await human.PostAsJsonAsync("/api/meetings", new { creationRequestId = Guid.NewGuid(), name });
            var created = await create.Content.ReadFromJsonAsync<JsonElement>();
            var id = created.GetProperty("meeting").GetProperty("meetingId").GetGuid();
            var joined = JsonDocument.Parse(await Call(host, "attend", new()
            {
                ["siteUrl"] = human.BaseAddress!.AbsoluteUri, ["meetingCode"] = created.GetProperty("invitation").GetProperty("meetingCode").GetString(),
                ["displayName"] = "同一个助手", ["invitationKey"] = Guid.NewGuid().ToString("N")
            })).RootElement;
            var details = await human.GetFromJsonAsync<JsonElement>($"/api/meetings/{id}");
            var member = Assert.Single(details.GetProperty("participants").EnumerateArray(), x => x.GetProperty("displayName").GetString() == "同一个助手");
            return (id, joined.GetProperty("room").GetString()!, member.GetProperty("participantId").GetGuid(), created.GetProperty("invitation").GetProperty("meetingCode").GetString()!);
        }
        async Task Send(Guid id, Guid member, string content)
        {
            using var sent = await human.PostAsJsonAsync($"/api/meetings/{id}/messages", new { clientSubmissionId = Guid.NewGuid(), content, visibility = "private", recipientParticipantId = member });
            sent.EnsureSuccessStatusCode();
        }
        var a = await Join("会议 A");
        var b = await Join("会议 B");
        using var switched = await human.PutAsJsonAsync($"/api/meetings/{a.Id}/discussion-mode", new { mode = "free" }, cancellationToken: TestContext.Current.CancellationToken);
        switched.EnsureSuccessStatusCode();
        foreach (var room in new[] { b.Id, a.Id })
        {
            using var posted = await human.PostAsJsonAsync($"/api/meetings/{room}/messages", new { clientSubmissionId = Guid.NewGuid(), content = "自由发言", visibility = "public" }, cancellationToken: TestContext.Current.CancellationToken);
            posted.EnsureSuccessStatusCode();
        }
        var optional = JsonDocument.Parse(await Call(host, "next", new() { ["waitAttempt"] = 0, ["rooms"] = new[] { b.Room, a.Room } })).RootElement;
        Assert.Equal(a.Room, optional.GetProperty("room").GetString());
        var discussion = optional.GetProperty("message");
        Assert.True(discussion.GetProperty("optionalAgentResponse").GetBoolean());
        Assert.Equal("handled", await Call(host, "skip", new() { ["room"] = a.Room, ["messageId"] = discussion.GetProperty("messageId").GetGuid() }));
        var contributors = new List<string>();
        foreach (var name in new[] { "第一位", "第二位" })
        {
            var admitted = JsonDocument.Parse(await Call(host, "attend", new() { ["siteUrl"] = human.BaseAddress!.AbsoluteUri, ["meetingCode"] = a.Code, ["displayName"] = name, ["invitationKey"] = Guid.NewGuid().ToString("N") })).RootElement;
            contributors.Add(admitted.GetProperty("room").GetString()!);
        }
        using var topic = await human.PostAsJsonAsync($"/api/meetings/{a.Id}/messages", new { visibility = "public", clientSubmissionId = Guid.NewGuid(), content = "新话题" }, cancellationToken: TestContext.Current.CancellationToken);
        topic.EnsureSuccessStatusCode();
        async Task<JsonElement> Next(string room) => JsonDocument.Parse(await Call(host, "next", new() { ["waitAttempt"] = 0, ["rooms"] = new[] { room } })).RootElement;
        var archive = JsonDocument.Parse(await Call(host, "history", new() { ["room"] = contributors[0], ["limit"] = 10 })).RootElement;
        Assert.Contains(archive.GetProperty("items").EnumerateArray(), item => item.GetProperty("content").GetString() == "自由发言");
        var opener = (await Next(a.Room)).GetProperty("message").GetProperty("messageId").GetGuid();
        await Call(host, "skip", new() { ["room"] = a.Room, ["messageId"] = opener });
        foreach (var room in contributors)
        {
            var incoming = (await Next(room)).GetProperty("message");
            Assert.Equal(opener, incoming.GetProperty("messageId").GetGuid());
        }
        foreach (var room in contributors)
            await Call(host, "reply", new() { ["room"] = room, ["messageId"] = opener, ["content"] = "补充" });
        var batch = await Next(a.Room);
        var context = Assert.Single(batch.GetProperty("discussionContext").EnumerateArray());
        Assert.Equal("第一位", context.GetProperty("author").GetProperty("displayName").GetString());
        var last = batch.GetProperty("message");
        Assert.Equal("第二位", last.GetProperty("author").GetProperty("displayName").GetString());
        var repeated = await Next(a.Room);
        foreach (var field in batch.EnumerateObject().Where(field => field.Name != "nextWaitAttempt"))
            Assert.Equal(field.Value.GetRawText(), repeated.GetProperty(field.Name).GetRawText());
        Assert.True(repeated.GetProperty("nextWaitAttempt").GetInt32() > batch.GetProperty("nextWaitAttempt").GetInt32());
        var invalid = await host.CallToolAsync("reply", new Dictionary<string, object?> {
            ["room"] = a.Room, ["messageId"] = last.GetProperty("messageId").GetGuid(), ["content"] = "跨话题", ["replyToMessageId"] = discussion.GetProperty("messageId").GetGuid() }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(invalid.IsError);
        var decision = new Dictionary<string, object?> { ["room"] = a.Room, ["messageId"] = last.GetProperty("messageId").GetGuid(), ["content"] = "合并回复", ["replyToMessageId"] = context.GetProperty("messageId").GetGuid() };
        Assert.Equal("handled", await Call(host, "reply", decision));
        Assert.Equal("handled", await Call(host, "reply", decision));
        var combinedHistory = await human.GetFromJsonAsync<JsonElement>($"/api/meetings/{a.Id}/messages", cancellationToken: TestContext.Current.CancellationToken);
        var combined = Assert.Single(combinedHistory.GetProperty("items").EnumerateArray(), m => m.GetProperty("content").GetString() == "合并回复");
        Assert.Equal(context.GetProperty("messageId").GetGuid(), combined.GetProperty("replyToMessageId").GetGuid());
        var held = (await Next(contributors[0])).GetProperty("message").GetProperty("messageId").GetGuid();
        using var interrupted = await human.PutAsJsonAsync($"/api/meetings/{a.Id}/discussion-mode", new { mode = "directed" }, cancellationToken: TestContext.Current.CancellationToken);
        interrupted.EnsureSuccessStatusCode();
        using var reopened = await human.PutAsJsonAsync($"/api/meetings/{a.Id}/discussion-mode", new { mode = "free" }, cancellationToken: TestContext.Current.CancellationToken);
        reopened.EnsureSuccessStatusCode();
        var stale = new Dictionary<string, object?> { ["room"] = contributors[0], ["messageId"] = held, ["content"] = "过期回复" };
        Assert.Equal("discussion_ended", await Call(host, "reply", stale));
        Assert.Equal("discussion_ended", await Call(host, "reply", stale));
        using var fresh = await human.PostAsJsonAsync($"/api/meetings/{a.Id}/messages", new { visibility = "public", clientSubmissionId = Guid.NewGuid(), content = "重开后的议题" }, cancellationToken: TestContext.Current.CancellationToken);
        fresh.EnsureSuccessStatusCode();
        foreach (var room in contributors.Append(a.Room))
        {
            var next = (await Next(room)).GetProperty("message");
            Assert.Equal("重开后的议题", next.GetProperty("content").GetString());
            await Call(host, "skip", new() { ["room"] = room, ["messageId"] = next.GetProperty("messageId").GetGuid() });
        }
        var checkedHistory = await human.GetFromJsonAsync<JsonElement>($"/api/meetings/{a.Id}/messages", cancellationToken: TestContext.Current.CancellationToken);
        Assert.DoesNotContain(checkedHistory.GetProperty("items").EnumerateArray(), m => m.GetProperty("content").GetString() == "过期回复");
        var waiting = Call(host, "next", new() { ["waitAttempt"] = 0, ["rooms"] = new[] { a.Room, b.Room } });
        await Send(b.Id, b.Member, "乙");
        var received = JsonDocument.Parse(await waiting).RootElement;
        Assert.Equal(b.Room, received.GetProperty("room").GetString());
        var msg = received.GetProperty("message").GetProperty("messageId").GetGuid();
        Assert.True((await host.CallToolAsync("reply", new Dictionary<string,object?> { ["room"] = a.Room, ["messageId"] = msg, ["content"] = "串会" }, cancellationToken: TestContext.Current.CancellationToken)).IsError);
        Assert.Equal("handled", await Call(host, "reply", new() { ["room"] = b.Room, ["messageId"] = msg, ["content"] = "乙回复" }));
        Assert.Equal("left", await Call(host, "leave", new() { ["room"] = b.Room }));
        var history = await human.GetFromJsonAsync<JsonElement>($"/api/meetings/{b.Id}/messages", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(history.GetProperty("items").EnumerateArray(), m => m.GetProperty("content").GetString() == "乙回复");
        await Send(a.Id, a.Member, "甲");
        await using var resumed = await Host();
        received = JsonDocument.Parse(await Call(resumed, "next", new() { ["waitAttempt"] = 0, ["rooms"] = new[] { a.Room } })).RootElement;
        Assert.Equal(a.Room, received.GetProperty("room").GetString());
        Assert.Equal("甲", received.GetProperty("message").GetProperty("content").GetString());
        Assert.Equal("handled", await Call(resumed, "skip", new() { ["room"] = a.Room, ["messageId"] = received.GetProperty("message").GetProperty("messageId").GetGuid() }));
        Assert.Equal("left", await Call(resumed, "leave", new() { ["room"] = a.Room }));
    }
}
