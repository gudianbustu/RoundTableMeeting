using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Repository.Sqlite.Database;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RoundTableMeeting.Abstraction.Services;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
namespace RoundTableMeeting.IntegrationTests;

public sealed class CurrentMcpTests
{
    internal static async Task<(string Session, JsonElement Result)> Initialize(HttpClient client)
    {
        using var response = await Rpc(client, null, "initialize", new { protocolVersion = "2025-11-25", capabilities = new { }, clientInfo = new { name = "current-mcp-tests", version = "2" } });
        var body = await Json(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (response.Headers.GetValues("Mcp-Session-Id").Single(), body.GetProperty("result").Clone());
    }
    internal static async Task<JsonElement> Call(HttpClient client, string session, string name, object arguments, bool success = true)
    {
        using var response = await Rpc(client, session, "tools/call", new { name, arguments });
        var rpc = await Json(response);
        Assert.True(rpc.TryGetProperty("result", out var result), rpc.ToString());
        Assert.True(result.TryGetProperty("structuredContent", out var body), result.ToString());
        Assert.True(success == body.GetProperty("succeeded").GetBoolean(), body.ToString());
        return success ? body.GetProperty("data").Clone() : body.Clone();
    }
    private static async Task<HttpResponseMessage> Rpc(HttpClient c, string? session, string method, object args)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = JsonContent.Create(new { jsonrpc = "2.0", id = Guid.NewGuid().ToString(), method, @params = args }) };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        if (session is not null) request.Headers.Add("Mcp-Session-Id", session);
        return await c.SendAsync(request);
    }
    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        var json = text.TrimStart().StartsWith('{') ? text : text.Split('\n').First(l => l.StartsWith("data:", StringComparison.Ordinal))[5..].Trim();
        return JsonDocument.Parse(json).RootElement.Clone();
    }
    private static async Task<JsonElement> Post(HttpClient c, string url, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Origin", "http://localhost:5173");
        using var response = await c.SendAsync(request); var result = await Json(response);
        Assert.True(response.IsSuccessStatusCode, result.ToString()); return result;
    }
    private static HttpClient Client(TestApplicationFactory f) => f.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, AllowAutoRedirect = false });
    [Fact]
    public async Task ToolsExposeCurrentConcreteSchemasAndNoTaskProtocol()
    {
        using var f = new TestApplicationFactory(); using var c = Client(f);
        var init = await Initialize(c); Assert.Equal("mcp-preview-v2", init.Result.GetProperty("serverInfo").GetProperty("version").GetString());
        using var response = await Rpc(c, init.Session, "tools/list", new { });
        var tools = (await Json(response)).GetProperty("result").GetProperty("tools").EnumerateArray().ToArray();
        string[] connectionTools = [
            "join_meeting", "get_meeting_info", "read_messages", "wait_messages",
            "send_message", "get_message", "get_submission", "list_attachments",
            "renew_agent_lease", "disconnect_agent", "leave_meeting", "get_meeting_status",
            "prepare_attachment_transfer"
        ];
        string[] roomTools = [
            "attend", "next", "stage_text_part", "submit_staged_text",
            "read_message_text", "rename_self", "list_participants", "history",
            "reply", "send_public_message", "send_private_message", "skip",
            "attachment_transfer", "leave"
        ];
        var names = tools.Select(t => t.GetProperty("name").GetString()!).ToArray();
        Assert.Equal(connectionTools.Concat(roomTools).Order(), names.Order());
        Assert.DoesNotContain(tools, t => t.GetProperty("name").GetString() is "wait_for_mention" or "reply_to_mention" or "confirm_context");
        Assert.All(tools.Where(t => connectionTools.Contains(t.GetProperty("name").GetString())), t => Assert.True(t.TryGetProperty("outputSchema", out _), t.ToString()));
    }
    [Fact]
    public async Task JoinPrivateVisibilityReplayFragmentWaitTakeoverFilesAndLeave()
    {
        using var f = new TestApplicationFactory(); using var human = Client(f); using var c = Client(f);
        await Post(human, "/api/auth/login", new { username = "alice", password = "test-password-alice" });
        var created = await Post(human, "/api/meetings", new { creationRequestId = Guid.NewGuid(), name = "MCP preview" });
        var meetingId = created.GetProperty("meeting").GetProperty("meetingId").GetGuid();
        var code = created.GetProperty("invitation").GetProperty("meetingCode").GetString();
        var workspace = await human.GetFromJsonAsync<JsonElement>($"/api/meetings/{meetingId}", cancellationToken: TestContext.Current.CancellationToken);
        var humanId = workspace.GetProperty("currentParticipant").GetProperty("participantId").GetGuid();
        var a = await Initialize(c); var b = await Initialize(c);
        var ja = await Call(c, a.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, meetingId, "AgentA") });
        using var roomResponse = await Rpc(c, a.Session, "tools/call", new { name = "attend",
            arguments = new { link = await SignedAgentInvite.Link(human, meetingId, "Room agent") } });
        var roomContent = (await Json(roomResponse)).GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString();
        using var admission = JsonDocument.Parse(roomContent!);
        Assert.Equal("joined", admission.RootElement.GetProperty("state").GetString());
        var jb = await Call(c, b.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, meetingId, "AgentB") });
        var aid = ja.GetProperty("connectionSessionId").GetGuid(); var ap = ja.GetProperty("participantId").GetGuid();
        var bid = jb.GetProperty("connectionSessionId").GetGuid();
        var repeated = await Call(c, a.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, meetingId, "AgentA") });
        Assert.Equal(aid, repeated.GetProperty("connectionSessionId").GetGuid());
        var humanPrivate = await Post(human, $"/api/meetings/{meetingId}/messages", new { clientSubmissionId = Guid.NewGuid(), content = "secret😀", visibility = "private", recipientParticipantId = ap });
        var hiddenId = humanPrivate.GetProperty("message").GetProperty("messageId").GetGuid();
        var hidden = await Call(c, b.Session, "read_messages", new { connectionSessionId = bid });
        Assert.Empty(hidden.GetProperty("items").EnumerateArray());
        Assert.Equal(0, hidden.GetProperty("visibleThroughSequence").GetInt64());
        var denied = await Call(c, b.Session, "get_message", new { connectionSessionId = bid, messageId = hiddenId }, false);
        Assert.Equal("message_not_found", denied.GetProperty("errorCode").GetString());
        var first = await Call(c, a.Session, "read_messages", new { connectionSessionId = aid, characterBudget = 6 });
        Assert.Equal("secret", first.GetProperty("items")[0].GetProperty("message").GetProperty("content").GetString());
        Assert.Equal(0, first.GetProperty("nextCursor").GetProperty("afterSequence").GetInt64());
        var last = await Call(c, a.Session, "read_messages", new { connectionSessionId = aid, contentOffset = 6, characterBudget = 1 });
        Assert.Equal("😀", last.GetProperty("items")[0].GetProperty("message").GetProperty("content").GetString());
        Assert.True(last.GetProperty("items")[0].GetProperty("complete").GetBoolean());
        var submission = Guid.NewGuid();
        var payload = new { connectionSessionId = aid, request = new { clientSubmissionId = submission, content = "private reply", replyToMessageId = hiddenId } };
        var sent = await Call(c, a.Session, "send_message", payload);
        Assert.Equal("private", sent.GetProperty("visibility").GetString());
        Assert.Equal("agent", sent.GetProperty("author").GetProperty("kind").GetString());
        Assert.Equal(humanId, sent.GetProperty("recipient").GetProperty("participantId").GetGuid());
        var replay = await Call(c, a.Session, "send_message", payload);
        Assert.Equal(sent.GetProperty("messageId").GetGuid(), replay.GetProperty("messageId").GetGuid());
        var mismatch = await Call(c, a.Session, "send_message", new { connectionSessionId = aid, request = new { visibility = "public", clientSubmissionId = submission, content = "changed" } }, false);
        Assert.Equal("submission_mismatch", mismatch.GetProperty("errorCode").GetString());
        var status = await Call(c, a.Session, "get_submission", new { connectionSessionId = aid, clientSubmissionId = submission });
        Assert.Equal("saved", status.GetProperty("status").GetString());
        var renewed = await Call(c, a.Session, "renew_agent_lease", new { connectionSessionId = aid });
        Assert.Equal(JsonValueKind.Null, renewed.GetProperty("lifecycleProof").ValueKind);
        var wait = await Call(c, a.Session, "wait_messages", new { connectionSessionId = aid, afterSequence = 2, timeoutSeconds = 1 });
        Assert.Equal("idle", wait.GetProperty("kind").GetString());
        var ticket = await Call(c, a.Session, "prepare_attachment_transfer", new { connectionSessionId = aid, direction = "upload" });
        var uploadId = Guid.NewGuid();
        using var upload = new HttpRequestMessage(HttpMethod.Post, $"/mcp-files?uploadRequestId={uploadId}&name=hello.txt") { Content = new StringContent("hello attachment") };
        upload.Headers.Authorization = new("Bearer", ticket.GetProperty("bearerToken").GetString());
        using var uploaded = await c.SendAsync(upload, TestContext.Current.CancellationToken); Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        var fileId = (await Json(uploaded)).GetProperty("attachmentId").GetGuid();
        var withFile = await Call(c, a.Session, "send_message", new { connectionSessionId = aid, request = new { clientSubmissionId = Guid.NewGuid(), content = "file", visibility = "private", recipientParticipantId = humanId, attachmentIds = new[] { fileId } } });
        Assert.Single(withFile.GetProperty("attachments").EnumerateArray());
        var ownDownload = await Call(c, a.Session, "prepare_attachment_transfer", new { connectionSessionId = aid, direction = "download", attachmentId = fileId });
        using var ownRequest = new HttpRequestMessage(HttpMethod.Get, "/mcp-files"); ownRequest.Headers.Authorization = new("Bearer", ownDownload.GetProperty("bearerToken").GetString());
        using var ownResponse = await c.SendAsync(ownRequest, TestContext.Current.CancellationToken); Assert.Equal(HttpStatusCode.OK, ownResponse.StatusCode);
        Assert.Equal("hello attachment", await ownResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var rangeRequest = new HttpRequestMessage(HttpMethod.Get, "/mcp-files"); rangeRequest.Headers.Authorization = new("Bearer", ownDownload.GetProperty("bearerToken").GetString());
        rangeRequest.Headers.Range = new(0, 4);
        using var rangeResponse = await c.SendAsync(rangeRequest, TestContext.Current.CancellationToken); Assert.Equal(HttpStatusCode.PartialContent, rangeResponse.StatusCode);
        Assert.Equal("hello", await rangeResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));        var downloadTicket = await Call(c, b.Session, "prepare_attachment_transfer", new { connectionSessionId = bid, direction = "download", attachmentId = fileId });
        using var download = new HttpRequestMessage(HttpMethod.Get, "/mcp-files"); download.Headers.Authorization = new("Bearer", downloadTicket.GetProperty("bearerToken").GetString());
        using var unavailable = await c.SendAsync(download, TestContext.Current.CancellationToken); Assert.Equal(HttpStatusCode.NotFound, unavailable.StatusCode);
        var next = await Initialize(c);
        await Call(c, a.Session, "disconnect_agent", new { connectionSessionId = aid });
        var takeover = await Call(c, next.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, meetingId, "AgentA"), joinMode = "reconnect" });
        Assert.Equal(ap, takeover.GetProperty("participantId").GetGuid());
        await Call(c, a.Session, "send_message", new { connectionSessionId = aid, request = new { visibility = "public", clientSubmissionId = Guid.NewGuid(), content = "stale" } }, false);
        using var staleUpload = new HttpRequestMessage(HttpMethod.Post, $"/mcp-files?uploadRequestId={Guid.NewGuid()}&name=x") { Content = new StringContent("bad") };
        staleUpload.Headers.Authorization = new("Bearer", ticket.GetProperty("bearerToken").GetString());
        using var stale = await c.SendAsync(staleUpload, TestContext.Current.CancellationToken); Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);
        var newId = takeover.GetProperty("connectionSessionId").GetGuid();
        await Call(c, next.Session, "disconnect_agent", new { connectionSessionId = newId });
        var unavailableJoin = await Call(c, next.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, meetingId, "AgentA"), joinMode = "reconnect" }, false);
        Assert.Equal("new_transport_required", unavailableJoin.GetProperty("errorCode").GetString());
        next = await Initialize(c);
        var reconnected = await Call(c, next.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, meetingId, "AgentA"), joinMode = "reconnect" });
        Assert.Equal(ap, reconnected.GetProperty("participantId").GetGuid()); newId = reconnected.GetProperty("connectionSessionId").GetGuid();        var left = await Call(c, next.Session, "leave_meeting", new { connectionSessionId = newId, operationId = Guid.NewGuid() });
        Assert.Equal("left", left.GetProperty("membershipState").GetString());
        var roster = await human.GetFromJsonAsync<JsonElement>($"/api/meetings/{meetingId}", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("left", roster.GetProperty("participants").EnumerateArray().Single(p => p.GetProperty("participantId").GetGuid() == ap).GetProperty("membershipState").GetString());
        var info = await Call(c, b.Session, "get_meeting_info", new { connectionSessionId = bid });
        Assert.Equal(humanId, info.GetProperty("participants").EnumerateArray().Single(p => p.GetProperty("isCreator").GetBoolean()).GetProperty("participantId").GetGuid());
        await Call(c, next.Session, "read_messages", new { connectionSessionId = newId }, false);
    }
    [Fact]
    public async Task WaitSkipsUnaddressedPublicMessagesAndStopsWhenMeetingIsDeleted()
    {
        using var f = new TestApplicationFactory(); using var human = Client(f); using var c = Client(f);
        await Post(human, "/api/auth/login", new { username = "alice", password = "test-password-alice" });
        var created = await Post(human, "/api/meetings", new { creationRequestId = Guid.NewGuid(), name = "MCP wait" });
        var id = created.GetProperty("meeting").GetProperty("meetingId").GetGuid();
        var code = created.GetProperty("invitation").GetProperty("meetingCode").GetString();
        var session = await Initialize(c);
        var joined = await Call(c, session.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, id, "AgentA") });
        var connection = joined.GetProperty("connectionSessionId").GetGuid(); var participant = joined.GetProperty("participantId").GetGuid();
        await Post(human, $"/api/meetings/{id}/messages", new { visibility = "public", clientSubmissionId = Guid.NewGuid(), content = "ordinary" });
        var waiting = Call(c, session.Session, "wait_messages", new { connectionSessionId = connection, timeoutSeconds = 5 });
        await Post(human, $"/api/meetings/{id}/messages", new { visibility = "public", clientSubmissionId = Guid.NewGuid(), content = "@AgentA inspect", mentionCandidates = new[] { new { participantId = participant, startOffset = 0, length = 7 } } });
        var result = await waiting.WaitAsync(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);
        Assert.Single(result.GetProperty("items").EnumerateArray()); Assert.Equal(2, result.GetProperty("nextCursor").GetProperty("afterSequence").GetInt64());
        await using (var scope = f.Services.CreateAsyncScope())
        {
            var activity = await scope.ServiceProvider.GetRequiredService<IAgentActivityService>().FindAsync(id, participant, TestContext.Current.CancellationToken);
            Assert.Equal("waiting", activity!.State); Assert.Null(activity.ActiveTaskId);
            var online = await scope.ServiceProvider.GetRequiredService<RoundTableMeeting.AgentCollaboration.CurrentMcpSessionService>().GetOnlineAsync(id, CancellationToken.None);
            Assert.Contains(participant, online);
        }
        var deletingWait = Call(c, session.Session, "wait_messages", new { connectionSessionId = connection, afterSequence = 2, timeoutSeconds = 5 }, false);
        await Post(human, $"/api/meetings/{id}/deletion", new { confirmationName = "MCP wait", operationId = Guid.NewGuid() });
        await deletingWait.WaitAsync(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);
        for (var attempt = 0; attempt < 100; attempt++)
        {
            using var available = await human.GetAsync($"/api/meetings/{id}", TestContext.Current.CancellationToken);
            if (available.StatusCode == System.Net.HttpStatusCode.NotFound) break;
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
        var gone = await Call(c, session.Session, "get_meeting_status", new { meetingId = id, lifecycleProof = joined.GetProperty("lifecycleProof").GetString() }, false);
        Assert.Equal("meeting_not_found", gone.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task ExpiredLeaseRequiresNewTransportAndKeepsParticipantIdentity()
    {
        using var original = new TestApplicationFactory(); var clock = new ManualTimeProvider();
        using var f = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => { services.RemoveAll<TimeProvider>(); services.AddSingleton<TimeProvider>(clock); }));
        using var human = f.CreateClient(); using var c = f.CreateClient();
        await Post(human, "/api/auth/login", new { username = "alice", password = "test-password-alice" });
        var created = await Post(human, "/api/meetings", new { creationRequestId = Guid.NewGuid(), name = "MCP expiry" });
        var code = created.GetProperty("invitation").GetProperty("meetingCode").GetString();
        var session = await Initialize(c); var next = await Initialize(c);
        var joined = await Call(c, session.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, created.GetProperty("meeting").GetProperty("meetingId").GetGuid(), "Expiring") });
        await Call(c, next.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, created.GetProperty("meeting").GetProperty("meetingId").GetGuid(), "Expiring") }, false);
        var online = await Call(c, next.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, created.GetProperty("meeting").GetProperty("meetingId").GetGuid(), "Expiring"), joinMode = "reconnect" }, false);
        Assert.Equal("agent_online", online.GetProperty("errorCode").GetString());
        clock.Advance(TimeSpan.FromMinutes(6));
        var expired = await Call(c, session.Session, "renew_agent_lease", new { connectionSessionId = joined.GetProperty("connectionSessionId").GetGuid() }, false);
        Assert.Equal("connection_expired_reconnect", expired.GetProperty("errorCode").GetString());
        var recovered = await Call(c, next.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, created.GetProperty("meeting").GetProperty("meetingId").GetGuid(), "Expiring"), joinMode = "reconnect" });
        Assert.Equal(joined.GetProperty("participantId").GetGuid(), recovered.GetProperty("participantId").GetGuid());
        Assert.Equal(2, recovered.GetProperty("connectionGeneration").GetInt64());
        var participantId = recovered.GetProperty("participantId").GetGuid();
        await using var scope = f.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
        Assert.Equal(1, await db.Set<MeetingJoinFact>().CountAsync(fact => fact.ParticipantId == participantId, TestContext.Current.CancellationToken));
    }    [Fact]
    public async Task FreeDiscussionIsCreatorControlledAndUsesTheModeWhenEachMessageWasSent()
    {
        using var factory = new TestApplicationFactory();
        using var creator = Client(factory);
        using var peer = Client(factory);
        using var agents = Client(factory);
        await Post(creator, "/api/auth/login", new { username = "alice", password = "test-password-alice" });
        await Post(peer, "/api/auth/login", new { username = "bob", password = "test-password-bob" });
        var created = await Post(creator, "/api/meetings", new { creationRequestId = Guid.NewGuid(), name = "Discussion" });
        var id = created.GetProperty("meeting").GetProperty("meetingId").GetGuid();
        Assert.False(created.GetProperty("meeting").GetProperty("freeDiscussion").GetBoolean());
        var code = created.GetProperty("invitation").GetProperty("meetingCode").GetString();
        await Post(peer, "/api/meetings/join", new { meetingCode = code, displayName = "Bob" });
        async Task<HttpStatusCode> Mode(HttpClient client, string mode)
        {
            using var req = new HttpRequestMessage(HttpMethod.Put, $"/api/meetings/{id}/discussion-mode") { Content = JsonContent.Create(new { mode }) };
            req.Headers.Add("Origin", "http://localhost:5173");
            using var response = await client.SendAsync(req);
            return response.StatusCode;
        }
        async Task<(string Session, Guid Connection, Guid Participant)> Join(string displayName)
        {
            var init = await Initialize(agents);
            var join = await Call(agents, init.Session, "join_meeting", new { link = await SignedAgentInvite.Link(creator, id, displayName) });
            return (init.Session, join.GetProperty("connectionSessionId").GetGuid(), join.GetProperty("participantId").GetGuid());
        }
        var a = await Join("Alpha");
        var b = await Join("Beta");
        Task<JsonElement> Send(string content) => Post(creator, $"/api/meetings/{id}/messages", new { visibility = "public", clientSubmissionId = Guid.NewGuid(), content });
        await Send("before");
        Assert.Equal(HttpStatusCode.Forbidden, await Mode(peer, "free"));
        Assert.Equal(HttpStatusCode.BadRequest, await Mode(creator, "invalid"));
        Assert.Equal(HttpStatusCode.NoContent, await Mode(creator, "free"));
        Assert.Equal(HttpStatusCode.NoContent, await Mode(creator, "free"));
        var topic = (await Send("optional")).GetProperty("message").GetProperty("messageId").GetGuid();
        await Post(creator, $"/api/meetings/{id}/messages", new { visibility = "public", clientSubmissionId = Guid.NewGuid(), content = "@Alpha 请回答", mentionCandidates = new[] { new { participantId = a.Participant, startOffset = 0, length = 6 } } });
        await Post(creator, $"/api/meetings/{id}/messages", new { clientSubmissionId = Guid.NewGuid(), content = "private", visibility = "private", recipientParticipantId = b.Participant });
        await Call(agents, a.Session, "send_message", new { connectionSessionId = a.Connection, request = new { visibility = "public", clientSubmissionId = Guid.NewGuid(), content = "agent opinion" } });
        var late = await Join("Latecomer");
        for (var i = 2; i <= 4; i++)
            await Call(agents, a.Session, "send_message", new { connectionSessionId = a.Connection, request = new { visibility = "public", clientSubmissionId = Guid.NewGuid(), content = $"follow {i}" } });
        var latePage = await Call(agents, late.Session, "wait_messages", new { connectionSessionId = late.Connection, timeoutSeconds = 1 });
        Assert.Equal(new[] { "follow 2", "follow 3", "follow 4" }, latePage.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("message").GetProperty("content").GetString()));
        var lateHistory = await Call(agents, late.Session, "read_messages", new { connectionSessionId = late.Connection });
        Assert.Contains(lateHistory.GetProperty("items").EnumerateArray(), x => x.GetProperty("message").GetProperty("content").GetString() == "optional");
        var publicHistory = await creator.GetFromJsonAsync<JsonElement>($"/api/meetings/{id}/messages", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(publicHistory.GetProperty("items").EnumerateArray(), m => m.GetProperty("content").GetString() == "已开启自由讨论");
        var details = await peer.GetFromJsonAsync<JsonElement>($"/api/meetings/{id}", cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(details.GetProperty("freeDiscussion").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, await Mode(creator, "directed"));
        // 在任何下一次领取之前核实撤销已经和模式切换共同提交。
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
            var todos = await db.Set<SessionInboxEntry>().Where(e => e.MeetingId == id).ToArrayAsync(TestContext.Current.CancellationToken);
            Assert.Contains(todos, e => e.Purpose == "OptionalResponse");
            Assert.All(todos.Where(e => e.Purpose == "OptionalResponse"), e => Assert.True(e.Completed && e.Withdrawn));
            Assert.Contains(todos, e => e.Purpose == "ActionRequired" && !e.Withdrawn && !e.Completed);
        }
        var stopped = await Call(agents, late.Session, "send_message", new { connectionSessionId = late.Connection,
            request = new { clientSubmissionId = Guid.NewGuid(), content = "stale draft", replyToMessageId = topic } }, false);
        Assert.Equal("discussion_ended", stopped.GetProperty("errorCode").GetString());
        var unlinked = await Call(agents, late.Session, "send_message", new { connectionSessionId = late.Connection,
            request = new { visibility = "public", clientSubmissionId = Guid.NewGuid(), content = "unlinked stale draft" } }, false);
        Assert.Equal("reply_reference_required", unlinked.GetProperty("errorCode").GetString());
        await Call(agents, late.Session, "send_message", new { connectionSessionId = late.Connection,
            request = new { visibility = "public", clientSubmissionId = Guid.NewGuid(), content = "@Alpha 点名仍可用" } });
        await Send("after");
        foreach (var participant in new[] { a, b })
        {
            var page = await Call(agents, participant.Session, "wait_messages", new { connectionSessionId = participant.Connection, timeoutSeconds = 1 });
            var messages = page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("message")).ToArray();
            Assert.Equal(participant == a ? new[] { "@Alpha 请回答", "@Alpha 点名仍可用" } : new[] { "private" }, messages.Select(m => m.GetProperty("content").GetString()));
            Assert.False(messages[0].GetProperty("optionalAgentResponse").GetBoolean());
        }
    }
}
