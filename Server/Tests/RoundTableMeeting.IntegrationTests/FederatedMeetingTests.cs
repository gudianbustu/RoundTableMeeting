using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Hosting;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace RoundTableMeeting.IntegrationTests;

public sealed class FederatedMeetingTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EntryAcceptsInvitationFromAnotherDeploymentAndReusesRoomAfterReconnect(bool temporary)
    {
        using var peer = new TestApplicationFactory();
        peer.UseKestrel(0);
        using var human = peer.CreateClient();
        var site = human.BaseAddress!.AbsoluteUri;
        human.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        using var login = await human.PostAsJsonAsync("/api/auth/login", new { username = "alice", password = "test-password-alice" }, cancellationToken: TestContext.Current.CancellationToken);
        login.EnsureSuccessStatusCode();
        using var create = await human.PostAsJsonAsync("/api/meetings", new { creationRequestId = Guid.NewGuid(), name = "Peer" }, cancellationToken: TestContext.Current.CancellationToken);
        create.EnsureSuccessStatusCode();
        var created = await create.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        var invitation = created.GetProperty("invitation");
        var meetingId = created.GetProperty("meeting").GetProperty("meetingId").GetGuid();

        using var original = new TestApplicationFactory();
        using var entry = original.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["Federation:TrustedSites:0"] = site })));
        Task<McpClient> Connect() => McpClient.CreateAsync(new HttpClientTransport(new()
        {
            Endpoint = new Uri("http://localhost/mcp"), TransportMode = HttpTransportMode.StreamableHttp
        }, entry.CreateClient()));
        await using var first = await Connect();
        using var issue = await human.PostAsJsonAsync($"/api/meetings/{meetingId}/agent-invitations",
            new { temporary, displayName = "跨站助手", avatarId = "/Avatars/%E6%A8%A1%E5%9E%8B/Claude.png" }, cancellationToken: TestContext.Current.CancellationToken);
        issue.EnsureSuccessStatusCode();
        var ticket = (await issue.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken)).GetProperty("signedTicket").GetString();
        var link = new Uri(human.BaseAddress!, "agent/invite?t=" + ticket).AbsoluteUri;
        if (temporary) Assert.Matches("^s-[A-Z2-9]{20}$", ticket!);
        using var instructions = await human.GetAsync(link + "&step=next", TestContext.Current.CancellationToken);
        instructions.EnsureSuccessStatusCode();
        Assert.Contains(ticket!, await instructions.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var joined = await first.CallToolAsync("attend", new Dictionary<string, object?> { ["link"] = link }, cancellationToken: TestContext.Current.CancellationToken);
        var payload = Assert.Single(joined.Content.OfType<TextContentBlock>()).Text;
        Assert.False(joined.IsError == true, payload);
        var admission = JsonDocument.Parse(payload).RootElement;
        var room = admission.GetProperty("room").GetString();
        Assert.Matches("^[A-Za-z0-9_-]{22}$", room!);
        using var anonymous = peer.CreateClient();
        using var published = await anonymous.GetAsync("/agent/0.1.0/native-guide.txt", TestContext.Current.CancellationToken);
        published.EnsureSuccessStatusCode();
        Assert.Equal("text/plain", published.Content.Headers.ContentType?.MediaType);
        var guide = await published.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(guide, admission.GetProperty("guide").GetString());
        Assert.Contains("clientSubmissionId", guide);
        Assert.DoesNotContain(room!, guide);
        Assert.DoesNotContain(link, guide);
        await using var direct = await McpClient.CreateAsync(new HttpClientTransport(new()
        {
            Endpoint = new Uri(anonymous.BaseAddress!, "mcp"), TransportMode = HttpTransportMode.StreamableHttp
        }, anonymous), cancellationToken: TestContext.Current.CancellationToken);
        var local = await direct.CallToolAsync("attend", await SignedAgentInvite.Args(human, meetingId, "本地样本"), cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(local.IsError == true);
        Assert.Equal(guide, JsonDocument.Parse(Assert.Single(local.Content.OfType<TextContentBlock>()).Text).RootElement.GetProperty("guide").GetString());
        await using var resumed = await Connect();
        var args = await SignedAgentInvite.Args(human, meetingId, "收信助手");
        var recipientJoin = await resumed.CallToolAsync("attend", args, cancellationToken: TestContext.Current.CancellationToken);
        var recipientRoom = JsonDocument.Parse(Assert.Single(recipientJoin.Content.OfType<TextContentBlock>()).Text)
            .RootElement.GetProperty("room").GetString();
        Assert.Contains(await resumed.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken), tool => tool.Name == "list_participants");
        async Task<JsonElement[]> Members(string? handle)
        {
            var result = await resumed.CallToolAsync("list_participants", new Dictionary<string, object?> { ["room"] = handle });
            var payload = Assert.Single(result.Content.OfType<TextContentBlock>()).Text;
            Assert.False(result.IsError == true, payload);
            using var json = JsonDocument.Parse(payload);
            return json.RootElement.GetProperty("participants").EnumerateArray().Select(p => p.Clone()).ToArray();
        }
        var remoteMembers = await Members(room);
        var silentAgent = Assert.Single(remoteMembers, p => p.GetProperty("displayName").GetString() == "收信助手");
        Assert.Equal("agent", silentAgent.GetProperty("type").GetString());
        Assert.Equal("online", silentAgent.GetProperty("connectionState").GetString());
        Assert.NotEqual(Guid.Empty, silentAgent.GetProperty("participantId").GetGuid());
        var silentHuman = Assert.Single(remoteMembers, p => p.GetProperty("type").GetString() == "human");
        Assert.Equal("joined", silentHuman.GetProperty("membershipState").GetString());
        Assert.Equal("offline", silentHuman.GetProperty("connectionState").GetString());

        using var localHuman = entry.CreateClient();
        localHuman.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        using var localLogin = await localHuman.PostAsJsonAsync("/api/auth/login", new { username = "alice", password = "test-password-alice" }, cancellationToken: TestContext.Current.CancellationToken);
        localLogin.EnsureSuccessStatusCode();
        using var localCreate = await localHuman.PostAsJsonAsync("/api/meetings", new { creationRequestId = Guid.NewGuid(), name = "Local" }, cancellationToken: TestContext.Current.CancellationToken);
        localCreate.EnsureSuccessStatusCode();
        var localData = await localCreate.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        var localJoin = await resumed.CallToolAsync("attend", await SignedAgentInvite.Args(localHuman, localData.GetProperty("meeting").GetProperty("meetingId").GetGuid(), "Local agent"), cancellationToken: TestContext.Current.CancellationToken);
        var localRoom = JsonDocument.Parse(Assert.Single(localJoin.Content.OfType<TextContentBlock>()).Text).RootElement.GetProperty("room").GetString();
        var localMembers = await Members(localRoom);
        Assert.Contains(localMembers, p => p.GetProperty("displayName").GetString() == "Local agent");
        Assert.Empty(localMembers.Select(p => p.GetProperty("participantId").GetGuid())
            .Intersect(remoteMembers.Select(p => p.GetProperty("participantId").GetGuid())));
        Assert.True((await resumed.CallToolAsync("list_participants", new Dictionary<string, object?> { ["room"] = "invalid" }, cancellationToken: TestContext.Current.CancellationToken)).IsError);
        using var opened = await human.PutAsJsonAsync($"/api/meetings/{meetingId}/discussion-mode", new { mode = "free" }, cancellationToken: TestContext.Current.CancellationToken);
        opened.EnsureSuccessStatusCode();
        using var closed = await human.PutAsJsonAsync($"/api/meetings/{meetingId}/discussion-mode", new { mode = "directed" }, cancellationToken: TestContext.Current.CancellationToken);
        closed.EnsureSuccessStatusCode();
        var announcement = new Dictionary<string, object?> { ["room"] = room, ["clientSubmissionId"] = Guid.NewGuid(),
            ["content"] = "主动公告" };
        var posted = await first.CallToolAsync("send_public_message", announcement, cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(posted.IsError == true, Assert.Single(posted.Content.OfType<TextContentBlock>()).Text);
        var postedAgain = await resumed.CallToolAsync("send_public_message", announcement, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(Assert.Single(posted.Content.OfType<TextContentBlock>()).Text, Assert.Single(postedAgain.Content.OfType<TextContentBlock>()).Text);
        announcement["content"] = "复用提交 ID 修改内容";
        Assert.True((await resumed.CallToolAsync("send_public_message", announcement, cancellationToken: TestContext.Current.CancellationToken)).IsError);

        var send = new Dictionary<string, object?> { ["room"] = room, ["clientSubmissionId"] = Guid.NewGuid(),
            ["recipientDisplayName"] = "收信助手", ["content"] = "仅收件人可见" };
        var sent = await resumed.CallToolAsync("send_private_message", send, cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(sent.IsError == true, Assert.Single(sent.Content.OfType<TextContentBlock>()).Text);
        var replay = await resumed.CallToolAsync("send_private_message", send, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(Assert.Single(sent.Content.OfType<TextContentBlock>()).Text, Assert.Single(replay.Content.OfType<TextContentBlock>()).Text);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var inbox = await resumed.CallToolAsync("next", new Dictionary<string, object?> { ["waitAttempt"] = 0, ["room"] = recipientRoom }, cancellationToken: timeout.Token);
        var pending = JsonDocument.Parse(Assert.Single(inbox.Content.OfType<TextContentBlock>()).Text).RootElement.GetProperty("message");
        Assert.Equal("private", pending.GetProperty("visibility").GetString());
        Assert.Equal("仅收件人可见", pending.GetProperty("content").GetString());
        using var reopened = await human.PutAsJsonAsync($"/api/meetings/{meetingId}/discussion-mode", new { mode = "free" }, cancellationToken: TestContext.Current.CancellationToken);
        reopened.EnsureSuccessStatusCode();
        var topic = new Dictionary<string, object?> { ["room"] = recipientRoom, ["clientSubmissionId"] = Guid.NewGuid(),
            ["content"] = "独立的公开议题" };
        Assert.False((await resumed.CallToolAsync("send_public_message", topic, cancellationToken: TestContext.Current.CancellationToken)).IsError == true);
        var delivered = await resumed.CallToolAsync("next", new Dictionary<string, object?> { ["waitAttempt"] = 0, ["room"] = room }, cancellationToken: timeout.Token);
        var publicTurn = JsonDocument.Parse(Assert.Single(delivered.Content.OfType<TextContentBlock>()).Text).RootElement.GetProperty("message");
        Assert.Equal("独立的公开议题", publicTurn.GetProperty("content").GetString());
        Assert.True(publicTurn.GetProperty("optionalAgentResponse").GetBoolean());
        Assert.Equal(JsonValueKind.Null, publicTurn.GetProperty("replyToMessageId").ValueKind);

        var answer = new Dictionary<string, object?> { ["room"] = recipientRoom, ["clientSubmissionId"] = Guid.NewGuid(),
            ["recipientParticipantId"] = pending.GetProperty("author").GetProperty("participantId").GetGuid(), ["content"] = "另一条私信" };
        Assert.False((await resumed.CallToolAsync("send_private_message", answer, cancellationToken: TestContext.Current.CancellationToken)).IsError == true);
        var skip = await resumed.CallToolAsync("skip", new Dictionary<string, object?> { ["room"] = recipientRoom, ["messageId"] = pending.GetProperty("messageId").GetGuid() }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("handled", Assert.Single(skip.Content.OfType<TextContentBlock>()).Text);
        var visible = await human.GetFromJsonAsync<JsonElement>($"/api/meetings/{meetingId}/messages", cancellationToken: TestContext.Current.CancellationToken);
        Assert.DoesNotContain(visible.GetProperty("items").EnumerateArray(), m => m.GetProperty("visibility").GetString() == "private");
        var announcementRow = Assert.Single(visible.GetProperty("items").EnumerateArray(), m => m.GetProperty("content").GetString() == "主动公告");
        Assert.Equal("public", announcementRow.GetProperty("visibility").GetString());
        Assert.Equal("跨站助手", announcementRow.GetProperty("author").GetProperty("displayName").GetString());
        send["recipientDisplayName"] = "不存在的参会者";
        Assert.True((await resumed.CallToolAsync("send_private_message", send, cancellationToken: TestContext.Current.CancellationToken)).IsError);

        var leave = await resumed.CallToolAsync("leave", new Dictionary<string, object?> { ["room"] = room }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("left", Assert.Single(leave.Content.OfType<TextContentBlock>()).Text);
        Assert.True((await resumed.CallToolAsync("list_participants", new Dictionary<string, object?> { ["room"] = room }, cancellationToken: TestContext.Current.CancellationToken)).IsError);
        var departed = Assert.Single(await Members(recipientRoom), p => p.GetProperty("displayName").GetString() == "跨站助手");
        Assert.Equal("left", departed.GetProperty("membershipState").GetString());
        Assert.Equal("offline", departed.GetProperty("connectionState").GetString());
        args["link"] = "http://localhost:1/agent/invite?t=test";
        Assert.True((await resumed.CallToolAsync("attend", args, cancellationToken: TestContext.Current.CancellationToken)).IsError);
    }
}
