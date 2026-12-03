using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Domain.Repositories;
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
        var privateSubmission = new { visibility = "private", recipientParticipantId = recipientId,
            content = "@丙 私聊内引用", clientSubmissionId = Guid.NewGuid() };
        // 在隔离测试库模拟最后一项投递落库失败，重试前检查消息和网页投递均已回滚。
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
            var webTargetCount = await db.Set<WebEventTarget>().CountAsync(x => x.MeetingId == meetingId, ct);
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER FailSessionDelivery BEFORE INSERT ON SessionInboxEntries
                BEGIN SELECT RAISE(ABORT, 'session delivery write failure'); END;
                """, ct);
            using var failed = await web.PostAsJsonAsync(url, privateSubmission, ct);
            Assert.False(failed.IsSuccessStatusCode);
            Assert.False(await db.MeetingMessages.AnyAsync(m => m.MeetingId == meetingId && m.Content == privateSubmission.content, ct));
            Assert.Equal(webTargetCount, await db.Set<WebEventTarget>().CountAsync(x => x.MeetingId == meetingId, ct));
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER FailSessionDelivery", ct);
        }
        using var privatePost = await web.PostAsJsonAsync(url, privateSubmission, ct);
        using var privateRetry = await web.PostAsJsonAsync(url, privateSubmission, ct);
        privateRetry.EnsureSuccessStatusCode();
        privatePost.EnsureSuccessStatusCode();
        using var publicPost = await web.PostAsJsonAsync(url, new { visibility = "public", content = "@丙 公屏点名", clientSubmissionId = Guid.NewGuid() }, ct);
        publicPost.EnsureSuccessStatusCode();
        var otherId = workspace.GetProperty("participants").EnumerateArray()
            .Single(p => p.GetProperty("displayName").GetString() == "丙").GetProperty("participantId").GetGuid();
        async Task<IReadOnlyList<SessionInboxItem>> Pending(Guid who, long epoch)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var inbox = scope.ServiceProvider.GetRequiredService<ISessionInboxRepository>();
            return await inbox.PendingAsync(meetingId, who, epoch, 25, ct);
        }
        // 首次 next 之前，授权结果已经提交；HTTP 重试没有额外写入。
        var durable = Assert.Single(await Pending(recipientId, 0));
        Assert.Equal("@丙 私聊内引用", durable.View.Message.Content);
        Assert.Equal("ActionRequired", durable.Purpose);
        Assert.Equal("@丙 公屏点名", Assert.Single(await Pending(otherId, 0)).View.Message.Content);
        Assert.Empty(await Pending(recipientId, 1));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var inbox = scope.ServiceProvider.GetRequiredService<ISessionInboxRepository>();
            await inbox.CompleteAsync(meetingId, otherId, 0, [durable.EventId], ct);
            await inbox.CompleteAsync(meetingId, recipientId, 1, [durable.EventId], ct);
        }
        var delivery = await Next(recipientRoom);
        var eventId = delivery.GetProperty("eventId").GetGuid();
        Assert.Equal(durable.EventId, eventId);
        Assert.Equal(durable.Guide, delivery.GetProperty("guide").GetString());
        Assert.Equal("SessionPromptDelivery", delivery.GetProperty("type").GetString());
        Assert.False(string.IsNullOrWhiteSpace(delivery.GetProperty("guide").GetString()));
        Assert.Equal("@丙 私聊内引用", delivery.GetProperty("message").GetProperty("content").GetString());
        Assert.Equal("private", delivery.GetProperty("message").GetProperty("visibility").GetString());
        Assert.Equal(eventId, (await Next(recipientRoom)).GetProperty("eventId").GetGuid());
        Assert.Equal("@丙 公屏点名", (await Next(otherRoom)).GetProperty("message").GetProperty("content").GetString());
    }
}
