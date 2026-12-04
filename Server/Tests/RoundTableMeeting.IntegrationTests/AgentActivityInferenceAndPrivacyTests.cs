using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.AgentCollaboration;
using RoundTableMeeting.Application.RealtimeChat;
using RoundTableMeeting.Authentication;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.RealtimeChat;
using RoundTableMeeting.Repository.Sqlite.Database;
using static RoundTableMeeting.IntegrationTests.MeetingHttpTestHelpers;

namespace RoundTableMeeting.IntegrationTests;

public sealed class AgentActivityInferenceAndPrivacyTests
{
    [Fact]
    public async Task WebModeRequestsHandOffThePendingReadAndLeaveReachesWakeStream()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new TestApplicationFactory();
        using var human = factory.CreateClient();
        using var plugin = factory.CreateClient();
        human.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        await LoginAsync(human, "alice", "test-password-alice");
        var meeting = await CreateMeetingAsync(human, "Plugin handoff");
        var link = await SignedAgentInvite.Link(human, meeting.MeetingId, "Worker");
        var join = await plugin.PostAsJsonAsync("/api/agent/plugin/join", new { link, admissionId = Guid.NewGuid() }, ct);
        var member = await join.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        var room = member.GetProperty("room").GetString();
        var participant = member.GetProperty("participantId").GetGuid();
        var control = $"/api/meetings/{meeting.MeetingId}/participants/{participant}/control/";
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/agent/plugin/events") { Content = JsonContent.Create(new { room }) };
        using var stream = await plugin.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        using var reader = new StreamReader(await stream.EnsureSuccessStatusCode().Content.ReadAsStreamAsync(ct));
        async Task<JsonElement> ReadFrame(string state)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            while (await reader.ReadLineAsync(timeout.Token) is { } line)
            {
                var frame = JsonSerializer.Deserialize<JsonElement>(line);
                if (frame.GetProperty("state").GetString() == state) return frame;
            }
            throw new EndOfStreamException();
        }
        await ReadFrame("mode");
        (await human.PostAsync(control + "next", null, ct)).EnsureSuccessStatusCode();
        var request = await ReadFrame("control");
        Assert.Equal("next", request.GetProperty("purpose").GetString());
        var waiting = plugin.PostAsJsonAsync("/api/agent/plugin/next", new { room, eventId = request.GetProperty("eventId").GetGuid() }, ct);
        await PostMentionAsync(human, meeting.MeetingId, participant, "@Worker check", ct);
        var result = await (await waiting.WaitAsync(TimeSpan.FromSeconds(12), ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("message", result.GetProperty("state").GetString());
        var messageId = result.GetProperty("message").GetProperty("messageId").GetGuid();
        (await plugin.PostAsJsonAsync("/api/agent/plugin/reply", new { room, messageId, content = "收到" }, ct)).EnsureSuccessStatusCode();
        waiting = plugin.PostAsJsonAsync("/api/agent/plugin/next", new { room, eventId = Guid.Empty }, ct);
        (await human.PostAsync(control + "wake", null, ct)).EnsureSuccessStatusCode();
        var wake = await ReadFrame("control");
        Assert.Equal("wake", wake.GetProperty("purpose").GetString());
        (await plugin.PostAsJsonAsync("/api/agent/plugin-control", new { room, mode = "wake", acknowledged = wake.GetProperty("eventId").GetGuid() }, ct)).EnsureSuccessStatusCode();
        Assert.Equal("mode_changed", (await (await waiting.WaitAsync(TimeSpan.FromSeconds(12), ct)).Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("state").GetString());
        (await human.PostAsync(control + "leave", null, ct)).EnsureSuccessStatusCode();
        await ReadFrame("leave_requested");
        (await plugin.PostAsJsonAsync("/api/agent/plugin/leave", new { room }, ct)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task PluginMentionShowsProcessingOnlyAfterMatchingChatRead()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new TestApplicationFactory();
        using var human = factory.CreateClient();
        using var client = factory.CreateClient();
        await LoginAsync(human, "alice", "test-password-alice");
        var meeting = await CreateMeetingAsync(human, "Plugin activity");
        var link = await SignedAgentInvite.Link(human, meeting.MeetingId, "Worker");
        var join = await client.PostAsJsonAsync("/api/agent/plugin/join", new { link, admissionId = Guid.NewGuid() }, ct);
        var member = await join.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        var room = member.GetProperty("room").GetString();
        var participant = member.GetProperty("participantId").GetGuid();
        var tracker = factory.Services.GetRequiredService<AgentActivityTracker>();
        string State() => Assert.Single(tracker.GetSnapshot(meeting.MeetingId, participant)).State;
        await PostMentionAsync(human, meeting.MeetingId, participant, "@Worker check", ct);

        using var streamRequest = new HttpRequestMessage(HttpMethod.Post, "/api/agent/plugin/events")
        {
            Content = JsonContent.Create(new { room })
        };
        using var stream = await client.SendAsync(streamRequest, HttpCompletionOption.ResponseHeadersRead, ct);
        using var reader = new StreamReader(await stream.EnsureSuccessStatusCode().Content.ReadAsStreamAsync(ct));
        using var item = JsonDocument.Parse((await reader.ReadLineAsync(ct))!);
        var eventId = item.RootElement.GetProperty("eventId").GetGuid();
        Assert.Equal("awaiting_wakeup", State());
        (await client.PostAsJsonAsync("/api/agent/plugin/accepted", new { room, eventId }, ct)).EnsureSuccessStatusCode();
        var stale = await client.PostAsJsonAsync("/api/agent/plugin/read", new { room, eventId = Guid.NewGuid() }, ct);
        Assert.Equal(System.Net.HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("awaiting_wakeup", State());
        (await client.PostAsJsonAsync("/api/agent/plugin/read", new { room, eventId }, ct)).EnsureSuccessStatusCode();
        Assert.Equal("processing", State());
    }

    [Fact]
    public async Task ToolsDoNotExposeCustomStatusToolAndRenewLeaseAcceptsSoftFailActivityNote()
    {
        var ct = TestContext.Current.CancellationToken;
        using var original = new TestApplicationFactory();
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
        var recorder = new ActivityEventRecorder();
        using var factory = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.RemoveAll<IAgentActivityNotifier>();
            services.AddSingleton<IAgentActivityNotifier>(recorder);
        }));

        using var human = factory.CreateClient();
        using var client = factory.CreateClient();
        await LoginAsync(human, "alice", "test-password-alice");
        var meeting = await CreateMeetingAsync(human, "Activity Inference");

        // Verify no standalone custom status MCP tools exist on either CurrentMcpTools or MultiMeetingTools.
        var session = await CurrentMcpTests.Initialize(client);
        var currentTools = await ListMcpToolsAsync(client, session.Session, ct);
        AssertForbiddenStatusToolsAbsent(currentTools);
        var renewSchema = currentTools.Single(t => t.GetProperty("name").GetString() == "renew_agent_lease").GetProperty("inputSchema");
        Assert.True(renewSchema.GetProperty("properties").TryGetProperty("activityNote", out _));

        await using var multiClient = await McpClient.CreateAsync(new HttpClientTransport(new()
        {
            Endpoint = new Uri(human.BaseAddress!, "/mcp"),
            TransportMode = HttpTransportMode.StreamableHttp
        }, factory.CreateClient()), cancellationToken: ct);
        var multiTools = await multiClient.ListToolsAsync(cancellationToken: ct);
        foreach (var forbidden in new[] { "set_status", "report_activity", "set_activity", "update_status", "update_activity" })
            Assert.DoesNotContain(multiTools, t => string.Equals(t.Name, forbidden, StringComparison.OrdinalIgnoreCase));

        // Join -> standby
        var joined = await CurrentMcpTests.Call(client, session.Session, "join_meeting", new { link = await SignedAgentInvite.Link(human, meeting.MeetingId, "Worker") });
        var connectionId = joined.GetProperty("connectionSessionId").GetGuid();
        var agentId = joined.GetProperty("participantId").GetGuid();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
        var humanId = (await db.MeetingParticipants.SingleAsync(p => p.MeetingId == meeting.MeetingId && p.ParticipantType == ParticipantType.Human, ct)).ID;

        var tracker = factory.Services.GetRequiredService<AgentActivityTracker>();
        Assert.Equal("standby", Assert.Single(tracker.GetSnapshot(meeting.MeetingId, humanId)).State);

        // X-RoundTable-Listen-Mode: wakeup -> awaiting_wakeup
        await CallMcpWithHeaders(client, session.Session, "wait_messages",
            new { connectionSessionId = connectionId, timeoutSeconds = 1 },
            new Dictionary<string, string> { ["X-RoundTable-Listen-Mode"] = "wakeup" }, ct);
        Assert.Equal("awaiting_wakeup", Assert.Single(tracker.GetSnapshot(meeting.MeetingId, humanId)).State);

        // Active wait without wakeup header -> standby
        await CurrentMcpTests.Call(client, session.Session, "wait_messages", new { connectionSessionId = connectionId, timeoutSeconds = 1 });
        Assert.Equal("standby", Assert.Single(tracker.GetSnapshot(meeting.MeetingId, humanId)).State);

        // Idle renew_agent_lease without activityNote must keep standby (must NOT misclassify keepalive as working)
        await CurrentMcpTests.Call(client, session.Session, "renew_agent_lease", new { connectionSessionId = connectionId });
        var afterIdleRenew = Assert.Single(tracker.GetSnapshot(meeting.MeetingId, humanId));
        Assert.Equal("standby", afterIdleRenew.State);
        Assert.Null(afterIdleRenew.ActivityText);

        // Public @ mention -> wait_messages delivers -> processing
        await PostMentionAsync(human, meeting.MeetingId, agentId, "@Worker check this", ct);
        var delivered = await CurrentMcpTests.Call(client, session.Session, "wait_messages", new { connectionSessionId = connectionId, timeoutSeconds = 2 });
        Assert.Single(delivered.GetProperty("items").EnumerateArray());
        var processing = Assert.Single(tracker.GetSnapshot(meeting.MeetingId, humanId));
        Assert.Equal("processing", processing.State);
        Assert.Equal("public", processing.Scope);
        Assert.Equal(AgentActivityTracker.DefaultProcessingText, processing.ActivityText);

        // renew_agent_lease without note -> default working text
        await CurrentMcpTests.Call(client, session.Session, "renew_agent_lease", new { connectionSessionId = connectionId });
        var workingDefault = Assert.Single(tracker.GetSnapshot(meeting.MeetingId, humanId));
        Assert.Equal("working", workingDefault.State);
        Assert.Equal(AgentActivityTracker.DefaultLongTaskText, workingDefault.ActivityText);

        // renew_agent_lease with normal note
        await CurrentMcpTests.Call(client, session.Session, "renew_agent_lease", new { connectionSessionId = connectionId, activityNote = "正在整理对比" });
        var workingNormal = Assert.Single(tracker.GetSnapshot(meeting.MeetingId, humanId));
        Assert.Equal("working", workingNormal.State);
        Assert.Equal("正在整理对比", workingNormal.ActivityText);

        // renew_agent_lease with overly long + multi-line + control chars -> Soft-fail (never fails, truncates cleanly)
        await CurrentMcpTests.Call(client, session.Session, "renew_agent_lease",
            new { connectionSessionId = connectionId, activityNote = "  \r\n正在\t执行超长且包含换行的任务描述用于验证三十二字符安全截断😀额外字符  " });
        var workingTruncated = Assert.Single(tracker.GetSnapshot(meeting.MeetingId, humanId));
        Assert.Equal("working", workingTruncated.State);
        Assert.DoesNotContain("\n", workingTruncated.ActivityText);
        Assert.DoesNotContain("\r", workingTruncated.ActivityText);
        Assert.True(workingTruncated.ActivityText!.EnumerateRunes().Count() <= 32);

        // prepare_attachment_transfer -> working attachment text
        await CurrentMcpTests.Call(client, session.Session, "prepare_attachment_transfer", new { connectionSessionId = connectionId, direction = "upload" });
        Assert.Equal(AgentActivityTracker.DefaultAttachmentTransferText, Assert.Single(tracker.GetSnapshot(meeting.MeetingId, humanId)).ActivityText);

        // TTL expiry via AgentConnectionStartupReconciler (advance 181s -> decays to standby, while DB lease is 300s so still online!)
        clock.Advance(TimeSpan.FromSeconds(181));
        var reconciler = factory.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<AgentConnectionStartupReconciler>().Single();
        await reconciler.ReconcileAsync(ct);
        var afterTtl = Assert.Single(tracker.GetSnapshot(meeting.MeetingId, humanId));
        Assert.Equal("standby", afterTtl.State);
        Assert.Null(afterTtl.ActivityText);

        // send_message clears active state back to standby
        await CurrentMcpTests.Call(client, session.Session, "renew_agent_lease", new { connectionSessionId = connectionId, activityNote = "即将回复" });
        Assert.Equal("working", Assert.Single(tracker.GetSnapshot(meeting.MeetingId, humanId)).State);
        await CurrentMcpTests.Call(client, session.Session, "send_message", new { connectionSessionId = connectionId, request = new { visibility = "public", clientSubmissionId = Guid.NewGuid(), content = "done" } });
        var afterSend = Assert.Single(tracker.GetSnapshot(meeting.MeetingId, humanId));
        Assert.Equal("standby", afterSend.State);
        Assert.Null(afterSend.ActivityText);

        // disconnect_agent -> offline and removed from snapshot
        await CurrentMcpTests.Call(client, session.Session, "disconnect_agent", new { connectionSessionId = connectionId });
        Assert.Empty(tracker.GetSnapshot(meeting.MeetingId, humanId));
        Assert.Contains(recorder.Events, e => e.ParticipantId == agentId && e.State == "offline");
    }

    [Fact]
    public async Task FreeDiscussionOptionalMessageDebouncesAndCancelsOnImmediateSkip()
    {
        var ct = TestContext.Current.CancellationToken;
        var recorder = new ActivityEventRecorder();
        using var original = new TestApplicationFactory();
        using var factory = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAgentActivityNotifier>();
            services.AddSingleton<IAgentActivityNotifier>(recorder);
        }));

        using var human = factory.CreateClient();
        human.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        await LoginAsync(human, "alice", "test-password-alice");
        var meeting = await CreateMeetingAsync(human, "Free Discussion Debounce");

        using var modeResp = await human.PutAsJsonAsync($"/api/meetings/{meeting.MeetingId}/discussion-mode", new { mode = "free" }, ct);
        modeResp.EnsureSuccessStatusCode();

        await using var mcp = await McpClient.CreateAsync(new HttpClientTransport(new()
        {
            Endpoint = new Uri(human.BaseAddress!, "/mcp"),
            TransportMode = HttpTransportMode.StreamableHttp
        }, factory.CreateClient()), cancellationToken: ct);

        var attendJson = await CallToolTextAsync(mcp, "attend", await SignedAgentInvite.Args(human, meeting.MeetingId, "FreeAgent"), ct);
        var room = JsonDocument.Parse(attendJson).RootElement.GetProperty("room").GetString()!;

        // 1. Optional message -> immediate skip within 1.5s -> processing must NEVER be broadcast.
        await PostHumanMessageAsync(human, meeting.MeetingId, "any thoughts 1?");
        var firstDelivery = JsonDocument.Parse(await CallToolTextAsync(mcp, "next", new() { ["room"] = room, ["waitAttempt"] = 0 }, ct)).RootElement;
        var firstId = firstDelivery.GetProperty("message").GetProperty("messageId").GetGuid();
        Assert.Equal("handled", await CallToolTextAsync(mcp, "skip", new() { ["room"] = room, ["messageId"] = firstId }, ct));
        await Task.Delay(1700, ct);
        Assert.DoesNotContain(recorder.Events, e => e.State == "processing");

        // 2. Optional message -> wait > 1.6s -> processing IS broadcast; stage_text_part -> working; reply -> standby.
        await PostHumanMessageAsync(human, meeting.MeetingId, "any thoughts 2?");
        var secondDelivery = JsonDocument.Parse(await CallToolTextAsync(mcp, "next", new() { ["room"] = room, ["waitAttempt"] = 1 }, ct)).RootElement;
        var secondId = secondDelivery.GetProperty("message").GetProperty("messageId").GetGuid();
        await Task.Delay(1700, ct);
        Assert.Contains(recorder.Events, e => e.State == "processing" && e.Scope == "public");

        await CallToolTextAsync(mcp, "stage_text_part", new()
        {
            ["room"] = room,
            ["draftId"] = Guid.NewGuid(),
            ["index"] = 0,
            ["partCount"] = 1,
            ["totalBytes"] = 5,
            ["content"] = "hello"
        }, ct);
        Assert.Contains(recorder.Events, e => e.State == "working" && e.ActivityText == AgentActivityTracker.DefaultStageTextPartText);

        Assert.Equal("handled", await CallToolTextAsync(mcp, "reply", new() { ["room"] = room, ["messageId"] = secondId, ["content"] = "here is my view" }, ct));
        Assert.Equal("standby", recorder.Snapshot[^1].State);
        Assert.Null(recorder.Snapshot[^1].ActivityText);

        Assert.Equal("left", await CallToolTextAsync(mcp, "leave", new() { ["room"] = room }, ct));
        Assert.Equal("offline", recorder.Snapshot[^1].State);
    }

    [Fact]
    public async Task PrivateActivityIsTargetedOnlyToPeerConnectionsAndHiddenFromThirdPartiesAndUninvolvedCreatorInSnapshot()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
        using var original = new TestApplicationFactory();
        using var factory = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));

        using var aliceClient = factory.CreateClient(new() { HandleCookies = true });
        using var bobClient = factory.CreateClient(new() { HandleCookies = true });
        using var charlieClient = factory.CreateClient(new() { HandleCookies = true });
        using var mcpClient = factory.CreateClient();

        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var charlie = UserAccount.Create("charlie", "Charlie");
            charlie.InitializePasswordHash(seedScope.ServiceProvider.GetRequiredService<IPasswordHasher<UserAccount>>().HashPassword(charlie, "test-password-charlie"));
            var db = seedScope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
            db.Add(charlie);
            await db.SaveChangesAsync(ct);
        }

        await LoginAsync(aliceClient, "alice", "test-password-alice");
        await LoginAsync(bobClient, "bob", "test-password-bob");
        await LoginAsync(charlieClient, "charlie", "test-password-charlie");

        var meeting = await CreateMeetingAsync(aliceClient, "Private Activity Isolation");
        var bobJoin = await JoinHumanAsync(bobClient, meeting.MeetingCode, "Bob");
        var charlieJoin = await JoinHumanAsync(charlieClient, meeting.MeetingCode, "Charlie");

        await using var scope = factory.Services.CreateAsyncScope();
        var dbCtx = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
        var aliceParticipant = await dbCtx.MeetingParticipants.SingleAsync(p => p.MeetingId == meeting.MeetingId && p.DisplayName == "Alice", ct);
        var bobId = bobJoin.GetProperty("currentParticipant").GetProperty("participantId").GetGuid();
        var charlieId = charlieJoin.GetProperty("currentParticipant").GetProperty("participantId").GetGuid();

        // Join AgentA via MCP.
        var session = await CurrentMcpTests.Initialize(mcpClient);
        var agentJoin = await CurrentMcpTests.Call(mcpClient, session.Session, "join_meeting", new { link = await SignedAgentInvite.Link(aliceClient, meeting.MeetingId, "AgentA") });
        var agentConnId = agentJoin.GetProperty("connectionSessionId").GetGuid();
        var agentId = agentJoin.GetProperty("participantId").GetGuid();

        var bobUserId = (await dbCtx.MeetingParticipants.SingleAsync(p => p.ID == bobId, ct)).UserId!.Value;
        var charlieUserId = (await dbCtx.MeetingParticipants.SingleAsync(p => p.ID == charlieId, ct)).UserId!.Value;
        var aliceUserId = aliceParticipant.UserId!.Value;

        async Task<MeetingChatSubscriptionDto> SubscribeAsAsync(Guid userId)
        {
            using var subHub = ActivatorUtilities.CreateInstance<MeetingChatHub>(scope.ServiceProvider);
            subHub.Context = new TestHubCaller(userId);
            subHub.Clients = new DummyCallerClients();
            subHub.Groups = new DummyGroups();
            try { return await subHub.SubscribeMeeting(meeting.MeetingId, Guid.NewGuid(), null); }
            finally { await subHub.UnsubscribeMeeting(); }
        }

        // Capture baseline snapshot revision & changedAt for uninvolved creator (Alice) and third party (Charlie) BEFORE private chat.
        var aliceBaseline = Assert.Single((await SubscribeAsAsync(aliceUserId)).AgentActivities, a => a.ParticipantId == agentId);
        var charlieBaseline = Assert.Single((await SubscribeAsAsync(charlieUserId)).AgentActivities, a => a.ParticipantId == agentId);
        Assert.Equal("standby", aliceBaseline.State);
        Assert.Equal("standby", charlieBaseline.State);

        var targets = dbCtx.Set<WebEventTarget>().AsNoTracking().Where(e => e.MeetingId == meeting.MeetingId && e.Type == "ShowAgentActivity");
        var cursor = await targets.MaxAsync(e => (long?)e.Position, ct) ?? 0;
        Task<WebEventTarget[]> ReadAsync() => targets.Where(e => e.Position > cursor).OrderBy(e => e.Position).ToArrayAsync(ct);
        static AgentActivityDto Payload(WebEventTarget entry) => JsonSerializer.Deserialize<AgentActivityDto>(entry.StatePayload!, JsonSerializerOptions.Web)!;
        clock.Advance(TimeSpan.FromSeconds(5));

        // Bob sends a private message to AgentA; AgentA receives it via wait_messages and calls renew_agent_lease.
        using var privPost = new HttpRequestMessage(HttpMethod.Post, $"/api/meetings/{meeting.MeetingId}/messages")
        {
            Content = JsonContent.Create(new { visibility = "private", recipientParticipantId = agentId, clientSubmissionId = Guid.NewGuid(), content = "secret between bob and agent" })
        };
        privPost.Headers.Add("Origin", "http://localhost:5173");
        (await bobClient.SendAsync(privPost, ct)).EnsureSuccessStatusCode();

        var delivered = await CurrentMcpTests.Call(mcpClient, session.Session, "wait_messages", new { connectionSessionId = agentConnId, timeoutSeconds = 2 });
        Assert.Single(delivered.GetProperty("items").EnumerateArray());
        clock.Advance(TimeSpan.FromSeconds(5));
        await CurrentMcpTests.Call(mcpClient, session.Session, "renew_agent_lease", new { connectionSessionId = agentConnId, activityNote = "正在分析私聊信息" });

        // Verify real-time push: private processing and working events were NEVER sent to Group, Alice, or Charlie — ONLY to Bob's connection!
        var privateEvents = await ReadAsync();
        Assert.Equal(2, privateEvents.Length);
        Assert.All(privateEvents, delivery => Assert.Equal(bobId, delivery.ReceiverId));

        var bobSnapshot = await SubscribeAsAsync(bobUserId);
        var bobSeenAgent = Assert.Single(bobSnapshot.AgentActivities, a => a.ParticipantId == agentId);
        Assert.Equal("working", bobSeenAgent.State);
        Assert.Equal("private", bobSeenAgent.Scope);
        Assert.Equal(bobId, bobSeenAgent.PeerParticipantId);
        Assert.Equal("正在分析私聊信息", bobSeenAgent.ActivityText);

        foreach (var (outsiderUserId, baseline) in new[] { (aliceUserId, aliceBaseline), (charlieUserId, charlieBaseline) })
        {
            var outsiderSnapshot = await SubscribeAsAsync(outsiderUserId);
            var seen = Assert.Single(outsiderSnapshot.AgentActivities, a => a.ParticipantId == agentId);
            Assert.Equal("standby", seen.State);
            Assert.Equal(baseline.Revision, seen.Revision);
            Assert.Equal(baseline.ChangedAt, seen.ChangedAt);
            Assert.Null(seen.Scope);
            Assert.Null(seen.PeerParticipantId);
            Assert.Null(seen.ActivityText);
            Assert.Null(seen.ExpiresAt);
        }

        // Reply back to Bob -> returns to standby. Must push ONLY to Bob (0 pushes to Group/Alice/Charlie), and outsider snapshot revision/changedAt must NOT jump!
        clock.Advance(TimeSpan.FromSeconds(5));
        await CurrentMcpTests.Call(mcpClient, session.Session, "send_message",
            new { connectionSessionId = agentConnId, request = new { visibility = "private", recipientParticipantId = bobId, clientSubmissionId = Guid.NewGuid(), content = "ack" } });
        var afterReplyEvents = await ReadAsync();
        Assert.Equal(3, afterReplyEvents.Length);
        Assert.All(afterReplyEvents, delivery => Assert.Equal(bobId, delivery.ReceiverId));

        var afterReplySnapshot = await SubscribeAsAsync(bobUserId);
        var afterReply = Assert.Single(afterReplySnapshot.AgentActivities, a => a.ParticipantId == agentId);
        Assert.Equal("standby", afterReply.State);
        Assert.Null(afterReply.ActivityText);
        Assert.Null(afterReply.PeerParticipantId);

        foreach (var (outsiderUserId, baseline) in new[] { (aliceUserId, aliceBaseline), (charlieUserId, charlieBaseline) })
        {
            var outsiderAfterReply = Assert.Single((await SubscribeAsAsync(outsiderUserId)).AgentActivities, a => a.ParticipantId == agentId);
            Assert.Equal("standby", outsiderAfterReply.State);
            Assert.Equal(baseline.Revision, outsiderAfterReply.Revision);
            Assert.Equal(baseline.ChangedAt, outsiderAfterReply.ChangedAt);
        }

        // Private TTL auto-decay via AgentConnectionStartupReconciler: 0 pushes to outsiders/Group, snapshot revision/changedAt unchanged!
        cursor = await targets.MaxAsync(e => e.Position, ct);
        clock.Advance(TimeSpan.FromSeconds(5));
        using var privPost2 = new HttpRequestMessage(HttpMethod.Post, $"/api/meetings/{meeting.MeetingId}/messages")
        {
            Content = JsonContent.Create(new { visibility = "private", recipientParticipantId = agentId, clientSubmissionId = Guid.NewGuid(), content = "second secret" })
        };
        privPost2.Headers.Add("Origin", "http://localhost:5173");
        (await bobClient.SendAsync(privPost2, ct)).EnsureSuccessStatusCode();
        var delivered2 = await CurrentMcpTests.Call(mcpClient, session.Session, "wait_messages", new { connectionSessionId = agentConnId, afterSequence = 2, timeoutSeconds = 2 });
        Assert.Single(delivered2.GetProperty("items").EnumerateArray());

        clock.Advance(TimeSpan.FromSeconds(91));
        var reconciler = factory.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<AgentConnectionStartupReconciler>().Single();
        await reconciler.ReconcileAsync(ct);

        var ttlEvents = await ReadAsync();
        Assert.Equal(2, ttlEvents.Length);
        Assert.Equal("processing", Payload(ttlEvents[0]).State);
        Assert.Equal("standby", Payload(ttlEvents[1]).State);
        Assert.All(ttlEvents, delivery => Assert.Equal(bobId, delivery.ReceiverId));
        foreach (var (outsiderUserId, baseline) in new[] { (aliceUserId, aliceBaseline), (charlieUserId, charlieBaseline) })
        {
            var outsiderAfterTtl = Assert.Single((await SubscribeAsAsync(outsiderUserId)).AgentActivities, a => a.ParticipantId == agentId);
            Assert.Equal("standby", outsiderAfterTtl.State);
            Assert.Equal(baseline.Revision, outsiderAfterTtl.Revision);
            Assert.Equal(baseline.ChangedAt, outsiderAfterTtl.ChangedAt);
        }

        // Subsequent public @mention after private history: GroupExcept sees baseline.Revision + 1 (no jump!), while Bob gets higher internal revision.
        cursor = await targets.MaxAsync(e => e.Position, ct);
        clock.Advance(TimeSpan.FromSeconds(5));
        await PostMentionAsync(aliceClient, meeting.MeetingId, agentId, "@AgentA public check", ct);
        var deliveredPublic = await CurrentMcpTests.Call(mcpClient, session.Session, "wait_messages", new { connectionSessionId = agentConnId, afterSequence = 3, timeoutSeconds = 2 });
        Assert.Single(deliveredPublic.GetProperty("items").EnumerateArray());

        var publicEvents = await ReadAsync();
        Assert.Equal(3, publicEvents.Length);
        foreach (var outsider in new[] { aliceParticipant.ID, charlieId })
        {
            var visible = Payload(Assert.Single(publicEvents, e => e.ReceiverId == outsider));
            Assert.Equal("processing", visible.State);
            Assert.Equal(aliceBaseline.Revision + 1, visible.Revision);
        }
        var bobPublic = Payload(Assert.Single(publicEvents, e => e.ReceiverId == bobId));
        Assert.Equal("processing", bobPublic.State);
        Assert.True(bobPublic.Revision > Payload(ttlEvents[1]).Revision);

        var aliceAfterPublic = Assert.Single((await SubscribeAsAsync(aliceUserId)).AgentActivities, a => a.ParticipantId == agentId);
        Assert.Equal("processing", aliceAfterPublic.State);
        Assert.Equal(aliceBaseline.Revision + 1, aliceAfterPublic.Revision);
    }

    private static async Task<JsonElement> JoinHumanAsync(HttpClient client, string meetingCode, string displayName)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/meetings/join")
        {
            Content = JsonContent.Create(new { meetingCode, displayName })
        };
        req.Headers.Add("Origin", "http://localhost:5173");
        using var resp = await client.SendAsync(req);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task PostMentionAsync(HttpClient client, Guid meetingId, Guid participantId, string content, CancellationToken ct)
    {
        var nameLength = content.IndexOf(' ', StringComparison.Ordinal);
        using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/meetings/{meetingId}/messages")
        {
            Content = JsonContent.Create(new
            {
                visibility = "public",
                clientSubmissionId = Guid.NewGuid(),
                content,
                mentionCandidates = new[] { new { participantId, startOffset = 0, length = nameLength } }
            })
        };
        req.Headers.Add("Origin", "http://localhost:5173");
        using var resp = await client.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
    }

    private static async Task<JsonElement[]> ListMcpToolsAsync(HttpClient client, string session, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = Guid.NewGuid().ToString(), method = "tools/list", @params = new { } })
        };
        req.Headers.Accept.ParseAdd("application/json, text/event-stream");
        req.Headers.Add("Mcp-Session-Id", session);
        using var resp = await client.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        var text = await resp.Content.ReadAsStringAsync(ct);
        var json = text.TrimStart().StartsWith('{') ? text : text.Split('\n').First(l => l.StartsWith("data:", StringComparison.Ordinal))[5..].Trim();
        return JsonDocument.Parse(json).RootElement.GetProperty("result").GetProperty("tools").EnumerateArray().Select(e => e.Clone()).ToArray();
    }

    private static async Task CallMcpWithHeaders(HttpClient client, string session, string name, object arguments, Dictionary<string, string> headers, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = Guid.NewGuid().ToString(), method = "tools/call", @params = new { name, arguments } })
        };
        req.Headers.Accept.ParseAdd("application/json, text/event-stream");
        req.Headers.Add("Mcp-Session-Id", session);
        foreach (var pair in headers) req.Headers.Add(pair.Key, pair.Value);
        using var resp = await client.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
    }

    private static async Task<string> CallToolTextAsync(McpClient client, string name, Dictionary<string, object?> args, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var response = await client.CallToolAsync(name, args, cancellationToken: timeout.Token);
        var text = Assert.Single(response.Content.OfType<TextContentBlock>()).Text;
        Assert.False(response.IsError == true, text);
        return text;
    }

    private static void AssertForbiddenStatusToolsAbsent(JsonElement[] tools)
    {
        var names = tools.Select(t => t.GetProperty("name").GetString()).ToArray();
        foreach (var forbidden in new[] { "set_status", "report_activity", "set_activity", "update_status", "update_activity" })
            Assert.DoesNotContain(names, n => string.Equals(n, forbidden, StringComparison.OrdinalIgnoreCase));
    }

    private sealed class ActivityEventRecorder : IAgentActivityNotifier
    {
        public ConcurrentQueue<AgentActivityDto> Events { get; } = new();
        public Task NotifyAsync(AgentActivityDto activity, bool notifyPresence = false, CancellationToken cancellationToken = default)
        {
            Events.Enqueue(activity);
            return Task.CompletedTask;
        }
        public AgentActivityDto[] Snapshot => Events.ToArray();
    }

    private sealed class DummyGroups : IGroupManager
    {
        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class DummyCallerClients : IHubCallerClients
    {
        private readonly IClientProxy proxy = new ActivityCaptureProxy();
        public IClientProxy All => proxy;
        public IClientProxy Caller => proxy;
        public IClientProxy Others => proxy;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => proxy;
        public IClientProxy Client(string connectionId) => proxy;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => proxy;
        public IClientProxy Group(string groupName) => proxy;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => proxy;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => proxy;
        public IClientProxy OthersInGroup(string name) => proxy;
        public IClientProxy User(string userId) => proxy;
        public IClientProxy Users(IReadOnlyList<string> userIds) => proxy;
    }

    private sealed class TestHubCaller(Guid userId) : HubCallerContext
    {
        public override string ConnectionId { get; } = Guid.NewGuid().ToString("N");
        public override string? UserIdentifier => userId.ToString();
        public override ClaimsPrincipal User { get; } = new(new ClaimsIdentity([new Claim(AuthenticationConstants.ClaimType, userId.ToString())], "test"));
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
        public override IFeatureCollection Features { get; } = new FeatureCollection();
        public override CancellationToken ConnectionAborted => CancellationToken.None;
        public override void Abort() { }
    }
}
