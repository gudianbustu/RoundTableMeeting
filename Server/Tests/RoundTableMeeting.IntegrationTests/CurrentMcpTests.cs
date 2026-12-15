using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.AgentCollaboration;
using RoundTableMeeting.Scene.Sdk;
using RoundTableMeeting.Scenes;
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
    private static async Task<string> RoomTool(HttpClient client, string session, string name, object arguments, bool success = true)
    {
        using var response = await Rpc(client, session, "tools/call", new { name, arguments });
        var rpc = await Json(response);
        Assert.True(rpc.TryGetProperty("result", out var result), rpc.ToString());
        var text = Assert.Single(result.GetProperty("content").EnumerateArray()).GetProperty("text").GetString()!;
        Assert.True((result.TryGetProperty("isError", out var error) && error.GetBoolean()) != success, text);
        return text;
    }

    private static async Task<JsonElement> RoomResult(HttpClient client, string session, string name, object arguments) =>
        JsonSerializer.Deserialize<JsonElement>(await RoomTool(client, session, name, arguments));

    private static async Task<(string Session, string Room, Guid Participant)> Attend(
        HttpClient client, HttpClient human, Guid id, string displayName)
    {
        var session = (await Initialize(client)).Session;
        var link = await SignedAgentInvite.Link(human, id, displayName);
        var result = await RoomResult(client, session, "attend", new { link });
        Assert.Equal("joined", result.GetProperty("state").GetString());
        return (session, result.GetProperty("room").GetString()!, result.GetProperty("participantId").GetGuid());
    }

    private static Task<JsonElement> Next(HttpClient client, (string Session, string Room, Guid Participant) agent, int waitAttempt) =>
        RoomResult(client, agent.Session, "next", new { room = agent.Room, waitAttempt })
            .WaitAsync(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);

    private static async Task Acknowledge(HttpClient client, (string Session, string Room, Guid Participant) agent, JsonElement delivery)
    {
        var eventId = delivery.GetProperty("eventId").GetGuid();
        Assert.True(bool.Parse(await RoomTool(client, agent.Session, "acknowledge_event", new { room = agent.Room, eventId })));
    }

    private static HttpRequestMessage Transfer(JsonElement ticket, HttpMethod method)
    {
        Assert.Equal(method.Method, ticket.GetProperty("method").GetString());
        var request = new HttpRequestMessage(method, ticket.GetProperty("url").GetString());
        request.Headers.Authorization = new("Bearer", ticket.GetProperty("bearerToken").GetString());
        return request;
    }

    [Fact]
    public async Task ToolsExposeCurrentConcreteSchemasAndNoTaskProtocol()
    {
        using var f = new TestApplicationFactory();
        using var c = Client(f);
        var init = await Initialize(c);
        Assert.Equal("mcp-preview-v2", init.Result.GetProperty("serverInfo").GetProperty("version").GetString());
        using var response = await Rpc(c, init.Session, "tools/list", new { });
        var tools = (await Json(response)).GetProperty("result").GetProperty("tools").EnumerateArray().ToArray();
        string[] connectionTools = [
            "join_meeting", "get_meeting_info", "renew_agent_lease", "disconnect_agent", "leave_meeting", "get_meeting_status"
        ];
        string[] roomTools = [
            "attend", "next", "acknowledge_event", "rename_self", "list_participants", "leave",
            "scene_tools", "scene_call", "room_chat_tools", "room_chat_call",
            "chat_history", "chat_send_public_message", "chat_send_private_message"
        ];
        var names = tools.Select(t => t.GetProperty("name").GetString()!).ToArray();
        Assert.Equal(connectionTools.Concat(roomTools).Order(), names.Order());
        Assert.DoesNotContain(tools, t => t.GetProperty("name").GetString() is "wait_for_mention" or "reply_to_mention" or "confirm_context");
        Assert.All(tools, tool => Assert.Equal("object", tool.GetProperty("inputSchema").GetProperty("type").GetString()));
        Assert.All(tools.Where(t => connectionTools.Contains(t.GetProperty("name").GetString())), t => Assert.True(t.TryGetProperty("outputSchema", out _), t.ToString()));
    }

    [Fact]
    public async Task JoinPrivateVisibilityReplayFragmentWaitTakeoverFilesAndLeave()
    {
        using var f = new TestApplicationFactory();
        using var human = Client(f);
        using var c = Client(f);
        await MeetingHttpTestHelpers.LoginAsync(human, "alice", "test-password-alice");
        var (meetingId, _) = await MeetingHttpTestHelpers.CreateMeetingAsync(human, "MCP preview");
        var ct = TestContext.Current.CancellationToken;
        var workspace = await human.GetFromJsonAsync<JsonElement>($"/api/meetings/{meetingId}", ct);
        var humanId = workspace.GetProperty("currentParticipant").GetProperty("participantId").GetGuid();
        var a = await Initialize(c);
        var b = await Initialize(c);
        var ja = await Call(c, a.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, meetingId, "AgentA") });
        var jb = await Call(c, b.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, meetingId, "AgentB") });
        var aid = ja.GetProperty("connectionSessionId").GetGuid();
        var ap = ja.GetProperty("participantId").GetGuid();
        var bid = jb.GetProperty("connectionSessionId").GetGuid();
        var repeated = await Call(c, a.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, meetingId, "AgentA") });
        Assert.Equal(aid, repeated.GetProperty("connectionSessionId").GetGuid());

        // 聊天由 attend 取得的私有房间句柄授权。连接会话只管理身份和租约。
        var author = await Attend(c, human, meetingId, "Room agent");
        var outsider = await Attend(c, human, meetingId, "Another agent");
        var room = author.Room;
        Task<JsonElement> ChatCall(string name, object input) =>
            RoomResult(c, author.Session, "room_chat_call", new { room, name, input });
        var operations = await RoomResult(c, author.Session, "room_chat_tools", new { room });
        var names = operations.GetProperty("tools").EnumerateArray().Select(tool => tool.GetProperty("name").GetString()).ToArray();
        Assert.Contains("chat_upload_attachment", names);
        Assert.Contains("chat_download_attachment", names);
        Assert.Contains("chat_read_message_text", names);
        var submissionId = Guid.NewGuid();
        var path = $"/api/rooms/{meetingId}/chat";
        var humanPrivate = await Post(human, path + "/send", new { submissionId, content = "secret😀", recipient = author.Participant });
        var hiddenId = humanPrivate.GetProperty("id").GetGuid();
        var saved = await Post(human, path + "/submissionResult", new { submissionId });
        Assert.Equal(hiddenId, saved.GetProperty("message").GetProperty("id").GetGuid());
        var hidden = await RoomResult(c, outsider.Session, "chat_history", new { room = outsider.Room });
        Assert.Empty(hidden.GetProperty("items").EnumerateArray());
        Assert.False(hidden.GetProperty("hasMoreBefore").GetBoolean());
        var denied = await RoomResult(c, outsider.Session, "chat_history", new { room = outsider.Room, messageId = hiddenId });
        Assert.Empty(denied.GetProperty("items").EnumerateArray());
        var visible = await RoomResult(c, author.Session, "chat_history", new { room, messageId = hiddenId });
        Assert.Equal("secret😀", Assert.Single(visible.GetProperty("items").EnumerateArray()).GetProperty("content").GetString());
        var notice = await Next(c, author, 0);
        Assert.Equal("event", notice.GetProperty("state").GetString());
        Assert.Equal("Notification", notice.GetProperty("purpose").GetString());
        Assert.Contains("secret😀", notice.GetProperty("guide").GetString());
        await Acknowledge(c, author, notice);
        await using (var scope = f.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
            Assert.False(await db.Set<SessionInboxEntry>().AnyAsync(row =>
                row.MeetingId == meetingId && row.ParticipantId == author.Participant && !row.Completed && !row.Withdrawn, ct));
        }

        var submission = Guid.NewGuid();
        var payload = new { room, clientSubmissionId = submission, content = "private reply", recipientParticipantId = humanId, replyToMessageId = hiddenId };
        var sent = await RoomResult(c, author.Session, "chat_send_private_message", payload);
        Assert.Equal("private", sent.GetProperty("visibility").GetString());
        Assert.Equal("agent", sent.GetProperty("authorKind").GetString());
        Assert.Equal(humanId, sent.GetProperty("recipient").GetGuid());
        Assert.Equal(hiddenId, sent.GetProperty("replyToMessageId").GetGuid());
        var replay = await RoomResult(c, author.Session, "chat_send_private_message", payload);
        Assert.Equal(sent.GetProperty("id").GetGuid(), replay.GetProperty("id").GetGuid());
        await RoomTool(c, author.Session, "chat_send_private_message", payload with { content = "changed" }, false);
        var unchanged = await RoomResult(c, author.Session, "chat_history", new { room });
        var snapshot = unchanged.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(new[] { "secret😀", "private reply" }, snapshot.Select(message => message.GetProperty("content").GetString()));

        // 短消息一次完整返回。长文本的偏移量按 UTF-8 字节计，分片不能切开表情。
        var body = "secret😀" + new string('x', 1_000_000);
        var longMessage = await RoomResult(c, author.Session, "chat_send_private_message", new
        {
            room, clientSubmissionId = Guid.NewGuid(), recipientParticipantId = humanId, content = body
        });
        var messageId = longMessage.GetProperty("id").GetGuid();
        var first = await ChatCall("chat_read_message_text", new { messageId, limitBytes = 8 });
        Assert.Equal("secret", first.GetProperty("content").GetString());
        Assert.Equal(6, first.GetProperty("nextOffsetBytes").GetInt64());
        var last = await ChatCall("chat_read_message_text", new { messageId, offsetBytes = 6, limitBytes = 4 });
        Assert.Equal("😀", last.GetProperty("content").GetString());
        Assert.Equal(10, last.GetProperty("nextOffsetBytes").GetInt64());
        var end = await ChatCall("chat_read_message_text", new { messageId, offsetBytes = 1_000_006, limitBytes = 4 });
        Assert.Equal("xxxx", end.GetProperty("content").GetString());
        Assert.Equal(JsonValueKind.Null, end.GetProperty("nextOffsetBytes").ValueKind);

        var ticket = await ChatCall("chat_upload_attachment", new { name = "hello.txt", uploadRequestId = Guid.NewGuid() });
        using var upload = Transfer(ticket, HttpMethod.Post);
        upload.Content = new StringContent("hello attachment");
        using var uploaded = await c.SendAsync(upload, ct);
        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        var fileId = (await Json(uploaded)).GetProperty("attachmentId").GetGuid();
        var withFile = await RoomResult(c, author.Session, "chat_send_private_message", new
        {
            room, clientSubmissionId = Guid.NewGuid(), content = "file", recipientParticipantId = humanId, attachmentIds = new[] { fileId }
        });
        Assert.Equal(fileId, Assert.Single(withFile.GetProperty("attachments").EnumerateArray()).GetProperty("attachmentId").GetGuid());
        var ownDownload = await ChatCall("chat_download_attachment", new { attachmentId = fileId });
        using var ownRequest = Transfer(ownDownload, HttpMethod.Get);
        using var ownResponse = await c.SendAsync(ownRequest, ct);
        Assert.Equal(HttpStatusCode.OK, ownResponse.StatusCode);
        Assert.Equal("hello attachment", await ownResponse.Content.ReadAsStringAsync(ct));
        using var rangeRequest = Transfer(ownDownload, HttpMethod.Get);
        rangeRequest.Headers.Range = new(0, 4);
        using var rangeResponse = await c.SendAsync(rangeRequest, ct);
        Assert.Equal(HttpStatusCode.PartialContent, rangeResponse.StatusCode);
        Assert.Equal("hello", await rangeResponse.Content.ReadAsStringAsync(ct));
        var unavailable = await RoomTool(c, outsider.Session, "room_chat_call", new
        {
            room = outsider.Room, name = "chat_download_attachment", input = new { attachmentId = fileId }
        }, false);
        Assert.DoesNotContain("bearerToken", unavailable);
        Assert.Equal("left", await RoomTool(c, author.Session, "leave", new { room }));
        await RoomTool(c, author.Session, "chat_send_public_message", new { room, clientSubmissionId = Guid.NewGuid(), content = "stale" }, false);
        using var staleUpload = Transfer(ticket, HttpMethod.Post);
        staleUpload.Content = new StringContent("bad");
        using var stale = await c.SendAsync(staleUpload, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);

        var renewed = await Call(c, a.Session, "renew_agent_lease", new { connectionSessionId = aid });
        Assert.Equal(JsonValueKind.Null, renewed.GetProperty("lifecycleProof").ValueKind);
        var next = await Initialize(c);
        await Call(c, a.Session, "disconnect_agent", new { connectionSessionId = aid });
        var takeover = await Call(c, next.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, meetingId, "AgentA"), joinMode = "reconnect" });
        Assert.Equal(ap, takeover.GetProperty("participantId").GetGuid());
        await Call(c, a.Session, "get_meeting_info", new { connectionSessionId = aid }, false);
        var newId = takeover.GetProperty("connectionSessionId").GetGuid();
        await Call(c, next.Session, "disconnect_agent", new { connectionSessionId = newId });
        var unavailableJoin = await Call(c, next.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, meetingId, "AgentA"), joinMode = "reconnect" }, false);
        Assert.Equal("new_transport_required", unavailableJoin.GetProperty("errorCode").GetString());
        next = await Initialize(c);
        var reconnected = await Call(c, next.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, meetingId, "AgentA"), joinMode = "reconnect" });
        Assert.Equal(ap, reconnected.GetProperty("participantId").GetGuid());
        newId = reconnected.GetProperty("connectionSessionId").GetGuid();
        var left = await Call(c, next.Session, "leave_meeting", new { connectionSessionId = newId, operationId = Guid.NewGuid() });
        Assert.Equal("left", left.GetProperty("membershipState").GetString());
        var roster = await human.GetFromJsonAsync<JsonElement>($"/api/meetings/{meetingId}", ct);
        Assert.Equal("left", roster.GetProperty("participants").EnumerateArray().Single(p => p.GetProperty("participantId").GetGuid() == ap).GetProperty("membershipState").GetString());
        var info = await Call(c, b.Session, "get_meeting_info", new { connectionSessionId = bid });
        Assert.Equal(humanId, info.GetProperty("participants").EnumerateArray().Single(p => p.GetProperty("isCreator").GetBoolean()).GetProperty("participantId").GetGuid());
        await Call(c, next.Session, "get_meeting_info", new { connectionSessionId = newId }, false);
    }

    [Fact]
    public async Task WaitSkipsUnaddressedPublicMessagesAndStopsWhenMeetingIsDeleted()
    {
        using var f = new TestApplicationFactory();
        using var human = Client(f);
        using var c = Client(f);
        var ct = TestContext.Current.CancellationToken;
        await MeetingHttpTestHelpers.LoginAsync(human, "alice", "test-password-alice");
        var (id, _) = await MeetingHttpTestHelpers.CreateMeetingAsync(human, "MCP wait");
        var session = await Initialize(c);
        var joined = await Call(c, session.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, id, "Observer") });
        var agent = await Attend(c, human, id, "AgentA");
        var participant = agent.Participant;
        var path = $"/api/rooms/{id}/chat/send";
        await Post(human, path, new { submissionId = Guid.NewGuid(), content = "ordinary" });
        var waiting = Next(c, agent, 0);
        var addressed = await Post(human, path, new { submissionId = Guid.NewGuid(), content = "@AgentA inspect",
            candidates = new[] { new { participantId = participant, startOffset = 0, length = 7 } } });
        var result = await waiting;
        Assert.Equal("event", result.GetProperty("state").GetString());
        Assert.Contains("@AgentA inspect", result.GetProperty("guide").GetString());
        Assert.Equal(2, addressed.GetProperty("sequence").GetInt64());
        await Acknowledge(c, agent, result);

        var deletingWait = Next(c, agent, result.GetProperty("nextWaitAttempt").GetInt32());
        await using (var scope = f.Services.CreateAsyncScope())
        {
            var activity = await scope.ServiceProvider.GetRequiredService<IAgentActivityService>().FindAsync(id, participant, ct);
            Assert.Equal("waiting", activity!.State);
            Assert.Null(activity.ActiveTaskId);
            var online = await scope.ServiceProvider.GetRequiredService<RoundTableMeeting.AgentCollaboration.CurrentMcpSessionService>().GetOnlineAsync(id, ct);
            Assert.Contains(participant, online);
        }
        await Post(human, $"/api/meetings/{id}/deletion", new { confirmationName = "MCP wait", operationId = Guid.NewGuid() });
        Assert.Equal("room_error", (await deletingWait).GetProperty("state").GetString());
        for (var attempt = 0; attempt < 100; attempt++)
        {
            using var available = await human.GetAsync($"/api/meetings/{id}", ct);
            if (available.StatusCode == HttpStatusCode.NotFound) break;
            await Task.Delay(50, ct);
        }
        var gone = await Call(c, session.Session, "get_meeting_status", new { meetingId = id, lifecycleProof = joined.GetProperty("lifecycleProof").GetString() }, false);
        Assert.Equal("meeting_not_found", gone.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task ExpiredDisplayLeavesClaimOpenAndReplayRepairsOnlyItsInboxRow()
    {
        var ct = TestContext.Current.CancellationToken;
        using var original = TestApplicationFactory.WithMeetingScene();
        var clock = new ManualTimeProvider();
        using var factory = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        using var human = factory.CreateClient();
        using var agent = factory.CreateClient();
        await MeetingHttpTestHelpers.LoginAsync(human, "alice", "test-password-alice");
        var (id, _) = await MeetingHttpTestHelpers.CreateMeetingAsync(human, "Expiry");
        var a = await Attend(agent, human, id, "Alpha");
        await Acknowledge(agent, a, await Next(agent, a, 0));
        var scene = await human.GetFromJsonAsync<JsonElement>($"/api/rooms/{id}/scene", ct);
        var sceneGeneration = scene.GetProperty("generation").GetGuid();
        var message = await Post(human, $"/api/rooms/{id}/chat/send", new { submissionId = Guid.NewGuid(),
            content = "@Alpha 追踪", candidates = new[] { new { participantId = a.Participant, startOffset = 0, length = 6 } } });
        var taskId = (await Next(agent, a, 1)).GetProperty("eventId").GetGuid();
        Task<JsonElement> Invoke(string name, object input) =>
            RoomResult(agent, a.Session, "scene_call", new { room = a.Room, sceneGeneration, name, input });
        Task<JsonElement> Report(object input) => Invoke("report_activity", input);
        async Task<JsonElement[]> Work() => (await human.GetFromJsonAsync<JsonElement[]>(
            $"/api/rooms/{id}/scene/{sceneGeneration}/activities", ct) ?? [])
            .Where(x => x.TryGetProperty("activityId", out var key) && key.ValueKind == JsonValueKind.String).ToArray();

        var first = await Report(new { action = "start", taskId, text = "整理材料" });
        var activityId = first.GetProperty("activityId").GetGuid();
        Assert.NotEqual(taskId, activityId);
        Assert.Equal(1, first.GetProperty("version").GetInt64());
        clock.Advance(AgentActivityTracker.DefaultProcessingTtl);
        Assert.Equal(activityId, Assert.Single(await Work()).GetProperty("activityId").GetGuid());
        clock.Advance(AgentActivityTracker.DefaultWorkingTtl - AgentActivityTracker.DefaultProcessingTtl);
        Assert.Empty(await Work());
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
        var inbox = db.Set<SessionInboxEntry>().Where(e => e.ID == taskId);
        var pending = await inbox.AsNoTracking().SingleAsync(ct);
        Assert.True(pending.Claimed && !pending.Completed && !pending.Withdrawn);
        var restarted = await Report(new { action = "start", taskId, text = "恢复整理" });
        var newId = restarted.GetProperty("activityId").GetGuid();
        Assert.NotEqual(activityId, newId);
        await RoomTool(agent, a.Session, "scene_call", new { room = a.Room, sceneGeneration, name = "report_activity",
            input = new { action = "update", activityId, text = "过期更新" } }, false);
        Assert.Equal(newId, Assert.Single(await Work()).GetProperty("activityId").GetGuid());
        var progress = scope.ServiceProvider.GetRequiredService<MeetingProgress>();
        var originalWork = Assert.Single(progress.Snapshot(id, sceneGeneration));
        var reply = new { taskId, content = "整理完毕" };
        var saved = await Invoke("reply", reply);
        Assert.Empty(await Work());

        // Simulate a committed chat reply with its separate inbox write still outstanding.
        Assert.True((await inbox.AsNoTracking().SingleAsync(ct)).Completed);
        Assert.Equal(1, await inbox.ExecuteUpdateAsync(update => update.SetProperty(e => e.Completed, false), ct));
        var messageId = message.GetProperty("id").GetGuid();
        var stillOpen = progress.Start(id, sceneGeneration, a.Participant, pending.RemovalEpoch, messageId, taskId,
            originalWork.Peer, originalWork.Owner!, "尚未收尾");
        var independent = await Report(new { action = "start", messageId, text = "复盘" });
        var independentId = independent.GetProperty("activityId").GetGuid();
        Assert.NotEqual(newId, independentId);
        Assert.NotEqual(stillOpen.ActivityId, independentId);
        Assert.Equal(2, (await Work()).Length);
        Assert.False((await inbox.AsNoTracking().SingleAsync(ct)).Completed);
        var replay = await Invoke("reply", reply);
        Assert.Equal(saved.GetProperty("id").GetGuid(), replay.GetProperty("id").GetGuid());
        Assert.True((await inbox.AsNoTracking().SingleAsync(ct)).Completed);
        Assert.Equal(independentId, Assert.Single(await Work()).GetProperty("activityId").GetGuid());
        await Report(new { action = "update", activityId = independentId, text = "继续复盘" });
        await Report(new { action = "finish", activityId = independentId });
        Assert.Empty(await Work());
    }

    [Fact]
    public async Task WithdrawalEndsOnlyTheMatchingActiveWork()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = TestApplicationFactory.WithMeetingScene();
        using var human = factory.CreateClient();
        using var agent = factory.CreateClient();
        await MeetingHttpTestHelpers.LoginAsync(human, "alice", "test-password-alice");
        var (id, _) = await MeetingHttpTestHelpers.CreateMeetingAsync(human, "Withdrawal");
        var a = await Attend(agent, human, id, "Alpha");
        await Acknowledge(agent, a, await Next(agent, a, 0));
        var scene = await human.GetFromJsonAsync<JsonElement>($"/api/rooms/{id}/scene", ct);
        var sceneGeneration = scene.GetProperty("generation").GetGuid();
        Task<JsonElement> Report(object input) => RoomResult(agent, a.Session, "scene_call",
            new { room = a.Room, sceneGeneration, name = "report_activity", input });
        async Task<(Guid Task, Guid Activity)> Start(int waitAttempt)
        {
            await Post(human, $"/api/rooms/{id}/chat/send", new { submissionId = Guid.NewGuid(),
                content = $"私聊材料 {waitAttempt}", recipient = a.Participant });
            var taskId = (await Next(agent, a, waitAttempt)).GetProperty("eventId").GetGuid();
            var work = await Report(new { action = "start", taskId, text = "准备回复" });
            return (taskId, work.GetProperty("activityId").GetGuid());
        }
        var first = await Start(1);
        var second = await Start(2);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
        var row = await db.Set<SessionInboxEntry>().AsNoTracking().SingleAsync(e => e.ID == first.Task, ct);
        var withdrawal = new SceneDelivery(Guid.NewGuid(), id, sceneGeneration, a.Participant, row.RemovalEpoch,
            SceneDeliveryPurpose.Notification, "撤回") { WithdrawActionId = first.Task };
        var inbox = scope.ServiceProvider.GetRequiredService<SceneInbox>();
        await inbox.Receive("meeting", withdrawal, ct);
        await inbox.Receive("meeting", withdrawal, ct);
        var progress = scope.ServiceProvider.GetRequiredService<MeetingProgress>().Snapshot(id, sceneGeneration);
        Assert.DoesNotContain(progress, w => w.TaskId == first.Task);
        Assert.Contains(progress, w => w.TaskId == second.Task && w.View.ActivityId == second.Activity);
        await RoomTool(agent, a.Session, "scene_call", new { room = a.Room, sceneGeneration, name = "report_activity",
            input = new { action = "finish", activityId = first.Activity } }, false);
        await Report(new { action = "update", activityId = second.Activity, text = "仍在处理" });
    }

    [Fact]
    public async Task LeaseHeartbeatDoesNotReplaceOrExtendWork()
    {
        var ct = TestContext.Current.CancellationToken;
        using var original = TestApplicationFactory.WithMeetingScene();
        var clock = new ManualTimeProvider();
        using var factory = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        using var human = factory.CreateClient();
        using var agent = factory.CreateClient();
        await MeetingHttpTestHelpers.LoginAsync(human, "alice", "test-password-alice");
        var (room, _) = await MeetingHttpTestHelpers.CreateMeetingAsync(human, "Lease");
        var (session, _) = await Initialize(agent);
        var joined = await Call(agent, session, "join_meeting", new { link = await SignedAgentInvite.Link(human, room, "Alpha") });
        var member = joined.GetProperty("participantId").GetGuid();
        var connectionSessionId = joined.GetProperty("connectionSessionId").GetGuid();
        var tracker = factory.Services.GetRequiredService<AgentActivityTracker>();
        var scene = await human.GetFromJsonAsync<JsonElement>($"/api/rooms/{room}/scene", ct);
        var generation = scene.GetProperty("generation").GetGuid();
        async Task<JsonElement> Snapshot() => Assert.Single(await human.GetFromJsonAsync<JsonElement[]>(
            $"/api/rooms/{room}/scene/{generation}/activities", ct) ?? [], a => a.GetProperty("member").GetGuid() == member);
        Task<JsonElement> Renew(string? activityNote) =>
            Call(agent, session, "renew_agent_lease", new { connectionSessionId, activityNote });

        await Renew(null);
        Assert.Equal("standby", (await Snapshot()).GetProperty("state").GetString());
        await Renew("  核对材料  ");
        var first = Assert.Single(tracker.GetSnapshot(room, member));
        Assert.Equal("核对材料", first.ActivityText);
        var active = await Snapshot();
        Assert.Equal("working", active.GetProperty("state").GetString());
        foreach (var note in new string?[] { null, "", "  \t\r\n", "\u0001\u0007" })
        {
            clock.Advance(TimeSpan.FromSeconds(10));
            await Renew(note);
            Assert.Equal(first, Assert.Single(tracker.GetSnapshot(room, member)));
            Assert.Equal(active.GetProperty("version").GetInt64(), (await Snapshot()).GetProperty("version").GetInt64());
        }
        await Renew("整理附件");
        var next = Assert.Single(tracker.GetSnapshot(room, member));
        Assert.Equal("整理附件", next.ActivityText);
        Assert.True(next.Revision > first.Revision && next.ExpiresAt > first.ExpiresAt);
        clock.Advance(AgentActivityTracker.DefaultWorkingTtl - TimeSpan.FromSeconds(1));
        await Call(agent, session, "renew_agent_lease", new { connectionSessionId });
        clock.Advance(TimeSpan.FromSeconds(1));
        await tracker.ExpireAsync(ct);
        Assert.Equal("standby", (await Snapshot()).GetProperty("state").GetString());
        Assert.Null(Assert.Single(tracker.GetSnapshot(room, member)).ActivityText);
        clock.Advance(TimeSpan.FromMinutes(2));
        await Call(agent, session, "get_meeting_info", new { connectionSessionId });
    }

    [Fact]
    public async Task ExpiredLeaseRequiresNewTransportAndKeepsParticipantIdentity()
    {
        using var original = new TestApplicationFactory(); var clock = new ManualTimeProvider();
        using var f = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => { services.RemoveAll<TimeProvider>(); services.AddSingleton<TimeProvider>(clock); }));
        using var human = f.CreateClient(); using var c = f.CreateClient();
        await Post(human, "/api/auth/login", new { username = "alice", password = "test-password-alice" });
        var created = await Post(human, "/api/meetings", new { creationRequestId = Guid.NewGuid(), name = "MCP expiry", sceneId = "meeting" });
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
    }

    [Fact]
    public async Task FreeDiscussionIsCreatorControlledAndUsesTheModeWhenEachMessageWasSent()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = TestApplicationFactory.WithMeetingScene();
        using var creator = Client(factory);
        using var peer = Client(factory);
        using var agents = Client(factory);
        await MeetingHttpTestHelpers.LoginAsync(creator, "alice", "test-password-alice");
        await MeetingHttpTestHelpers.LoginAsync(peer, "bob", "test-password-bob");
        var (id, code) = await MeetingHttpTestHelpers.CreateMeetingAsync(creator, "Discussion");
        await Post(peer, "/api/meetings/join", new { meetingCode = code, displayName = "Bob" });
        var scene = await creator.GetFromJsonAsync<JsonElement>($"/api/rooms/{id}/scene", ct);
        var sceneGeneration = scene.GetProperty("generation").GetGuid();
        var endpoint = $"/api/rooms/{id}/scene/meeting/{sceneGeneration}";
        var chat = $"/api/rooms/{id}/chat";

        async Task Mode(HttpClient client, string mode, string? denial = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint + "/setDiscussion") { Content = JsonContent.Create(new { mode }) };
            request.Headers.Add("Origin", "http://localhost:5173");
            using var response = await client.SendAsync(request, ct);
            var result = await Json(response);
            Assert.Equal(denial == null ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
            if (denial != null) Assert.Contains(denial, result.GetProperty("detail").GetString());
            else Assert.Equal(mode, result.GetProperty("mode").GetString());
        }
        async Task<(string Session, string Room, Guid Participant)> Join(string name)
        {
            var agent = await Attend(agents, creator, id, name);
            var welcome = await Next(agents, agent, 0);
            Assert.Equal("Notification", welcome.GetProperty("purpose").GetString());
            Assert.Contains("scene_tools", welcome.GetProperty("guide").GetString());
            await Acknowledge(agents, agent, welcome);
            return agent;
        }
        Task<JsonElement> Send(string content) => Post(creator, chat + "/send", new { submissionId = Guid.NewGuid(), content });
        Task<JsonElement> SceneCall((string Session, string Room, Guid Participant) agent, string name, object input) =>
            RoomResult(agents, agent.Session, "scene_call", new { room = agent.Room, sceneGeneration, name, input });

        Assert.Equal("directed", (await Post(creator, endpoint + "/discussion", new { })).GetProperty("mode").GetString());
        var a = await Join("Alpha");
        var b = await Join("Beta");
        await Send("before");
        await Mode(peer, "free", "只有房主");
        await Mode(creator, "invalid", "未知讨论模式");
        await Mode(creator, "free");
        await Mode(creator, "free");
        var topic = await Send("optional");
        await Post(creator, chat + "/send", new { submissionId = Guid.NewGuid(), content = "@Alpha 请回答",
            candidates = new[] { new { participantId = a.Participant, startOffset = 0, length = 6 } } });
        await Post(creator, chat + "/send", new { submissionId = Guid.NewGuid(), content = "private", recipient = b.Participant });
        await RoomResult(agents, a.Session, "chat_send_public_message", new { room = a.Room, clientSubmissionId = Guid.NewGuid(), content = "agent opinion" });
        var late = await Join("Latecomer");
        var catalog = await RoomResult(agents, late.Session, "scene_tools", new { room = late.Room });
        Assert.Equal(sceneGeneration, catalog.GetProperty("sceneGeneration").GetGuid());
        var operations = catalog.GetProperty("tools").EnumerateArray().Select(tool => tool.GetProperty("name").GetString()).ToArray();
        Assert.Contains("reply", operations);
        Assert.Contains("skip", operations);
        for (var i = 2; i <= 4; i++)
            await RoomResult(agents, a.Session, "chat_send_public_message", new { room = a.Room, clientSubmissionId = Guid.NewGuid(), content = $"follow {i}" });

        var lateHistory = await RoomResult(agents, late.Session, "chat_history", new { room = late.Room, limit = 10 });
        Assert.Contains(lateHistory.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == topic.GetProperty("id").GetGuid());
        var publicHistory = await Post(creator, chat + "/historyPage", new { });
        Assert.Single(publicHistory.GetProperty("items").EnumerateArray(), m => m.GetProperty("content").GetString() == "已切换为自由讨论。");
        Assert.Equal("free", (await Post(peer, endpoint + "/discussion", new { })).GetProperty("mode").GetString());

        // 切回点名模式前已投递或尚待交接的自由讨论待办都保留原用途。
        var optional = await Next(agents, a, 1);
        Assert.Contains("optional", optional.GetProperty("guide").GetString());
        var optionalId = optional.GetProperty("eventId").GetGuid();
        await Mode(creator, "directed");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
            var todo = await db.Set<SessionInboxEntry>().SingleAsync(row => row.ID == optionalId, ct);
            Assert.Equal("ActionRequired", todo.Purpose);
            Assert.True(todo.Claimed);
            Assert.False(todo.Completed || todo.Withdrawn);
        }
        var optionalWork = await SceneCall(a, "report_activity", new { action = "start", taskId = optionalId, text = "阅读讨论" });
        Assert.True((await SceneCall(a, "skip", new { taskId = optionalId })).GetProperty("skipped").GetBoolean());
        await RoomTool(agents, a.Session, "scene_call", new { room = a.Room, sceneGeneration, name = "report_activity",
            input = new { action = "update", activityId = optionalWork.GetProperty("activityId").GetGuid(), text = "跳过后更新" } }, false);
        await Acknowledge(agents, a, optional);
        // 晚加入者只能收到入会后产生的三个话题，允许逐条跳过或回复并幂等重试。
        for (var i = 2; i <= 4; i++)
        {
            var delivery = await Next(agents, late, i - 1);
            var guide = delivery.GetProperty("guide").GetString();
            Assert.Contains($"follow {i}", guide);
            Assert.Contains("skip", guide);
            var taskId = delivery.GetProperty("eventId").GetGuid();
            if (i < 4) Assert.True((await SceneCall(late, "skip", new { taskId })).GetProperty("skipped").GetBoolean());
            else
            {
                var input = new { taskId, content = "reply after mode switch" };
                var reply = await SceneCall(late, "reply", input);
                var replay = await SceneCall(late, "reply", input);
                Assert.Equal(reply.GetProperty("id").GetGuid(), replay.GetProperty("id").GetGuid());
                Assert.Equal("public", reply.GetProperty("visibility").GetString());
            }
            await Acknowledge(agents, late, delivery);
        }

        // 定向待办不能跳过，新的无点名公屏发言不会再触发可选待办。
        var direct = await Next(agents, a, 2);
        Assert.Contains("@Alpha 请回答", direct.GetProperty("guide").GetString());
        var directId = direct.GetProperty("eventId").GetGuid();
        var denial = await RoomTool(agents, a.Session, "scene_call", new
        {
            room = a.Room, sceneGeneration, name = "skip", input = new { taskId = directId }
        }, false);
        Assert.Contains("不能跳过", denial);
        await SceneCall(a, "reply", new { taskId = directId, content = "direct reply" });
        await Acknowledge(agents, a, direct);

        var betaTopic = await Next(agents, b, 1);
        Assert.Contains("optional", betaTopic.GetProperty("guide").GetString());
        await SceneCall(b, "skip", new { taskId = betaTopic.GetProperty("eventId").GetGuid() });
        await Acknowledge(agents, b, betaTopic);
        var privateDelivery = await Next(agents, b, 2);
        Assert.Contains("私聊消息", privateDelivery.GetProperty("guide").GetString());
        Assert.Contains("private", privateDelivery.GetProperty("guide").GetString());
        Assert.DoesNotContain("skip", privateDelivery.GetProperty("guide").GetString());
        var answer = await SceneCall(b, "reply", new { taskId = privateDelivery.GetProperty("eventId").GetGuid(), content = "private reply" });
        Assert.Equal("private", answer.GetProperty("visibility").GetString());
        await Acknowledge(agents, b, privateDelivery);

        await Send("after");
        var mention = await RoomResult(agents, late.Session, "chat_send_public_message", new
        {
            room = late.Room, clientSubmissionId = Guid.NewGuid(), content = "@Alpha 点名仍可用",
            candidates = new[] { new { participantId = a.Participant, startOffset = 0, length = 6 } }
        });
        Assert.Equal(a.Participant, Assert.Single(mention.GetProperty("mentions").EnumerateArray()).GetProperty("participantId").GetGuid());
        var addressed = await Next(agents, a, 3);
        Assert.Contains("@Alpha 点名仍可用", addressed.GetProperty("guide").GetString());
        Assert.DoesNotContain("skip", addressed.GetProperty("guide").GetString());
        var addressedId = addressed.GetProperty("eventId").GetGuid();
        var retry = await Next(agents, a, 3);
        Assert.Equal(addressedId, retry.GetProperty("eventId").GetGuid());
        Assert.False(bool.Parse(await RoomTool(agents, a.Session, "acknowledge_event", new { room = a.Room, eventId = addressedId })));
        var work = await SceneCall(a, "report_activity", new { action = "start", taskId = addressedId, text = "核对材料" });
        var activityId = work.GetProperty("activityId").GetGuid();
        await SceneCall(a, "report_activity", new { action = "update", activityId, text = "生成文档" });
        await SceneCall(a, "reply", new { taskId = addressedId, content = "已完成" });
        await Acknowledge(agents, a, addressed);
        await RoomTool(agents, a.Session, "scene_call", new { room = a.Room, sceneGeneration, name = "report_activity",
            input = new { action = "update", activityId, text = "迟到" } }, false);
    }
}
