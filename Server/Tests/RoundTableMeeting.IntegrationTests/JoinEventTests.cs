using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.IntegrationTests;

public sealed class JoinEventTests
{
    [Fact]
    public async Task AdmissionPersistsOneFactPerRevisionAndOnlyTargetsEligibleHumanMembers()
    {
        using var factory = new TestApplicationFactory();
        var ct = TestContext.Current.CancellationToken;
        using var owner = factory.CreateClient();
        using var guest = factory.CreateClient();
        owner.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        guest.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        await Post(owner, "/api/auth/login", new { username = "alice", password = "test-password-alice" });
        await Post(guest, "/api/auth/login", new { username = "bob", password = "test-password-bob" });
        var createRequest = new { creationRequestId = Guid.NewGuid(), name = "入会事实" };
        var created = await Post(owner, "/api/meetings", createRequest);
        var meetingId = created.GetProperty("meeting").GetProperty("meetingId").GetGuid();
        var creatorId = created.GetProperty("meeting").GetProperty("currentParticipant").GetProperty("participantId").GetGuid();
        var path = $"/api/meetings/{meetingId}";
        await Post(owner, "/api/meetings", createRequest);
        var join = new { meetingCode = created.GetProperty("invitation").GetProperty("meetingCode").GetString(), displayName = "Bob" };
        var joined = await Post(guest, "/api/meetings/join", join);
        var guestId = joined.GetProperty("currentParticipant").GetProperty("participantId").GetGuid();
        await Post(guest, "/api/meetings/join", join);
        using var exited = await guest.PostAsJsonAsync(path + "/leave", new { operationId = Guid.NewGuid() }, ct);
        exited.EnsureSuccessStatusCode();

        await using var host = await McpClient.CreateAsync(new HttpClientTransport(new()
        {
            Endpoint = new Uri(owner.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["X-RoundTable-Mode"] = "rooms" }
        }, factory.CreateClient()), cancellationToken: ct);
        async Task<string> Tool(string name, Dictionary<string,object?> args)
        {
            var reply = await host.CallToolAsync(name, args, cancellationToken: ct);
            var text = Assert.Single(reply.Content.OfType<TextContentBlock>()).Text;
            Assert.False(reply.IsError == true, text);
            return text;
        }
        var invitation = await SignedAgentInvite.Args(owner, meetingId, "入会助手");
        async Task<string> Attend() => JsonDocument.Parse(await Tool("attend", invitation)).RootElement.GetProperty("room").GetString()!;
        var room = await Attend();
        Assert.Equal(room, await Attend());
        var snapshot = await owner.GetFromJsonAsync<JsonElement>(path, ct);
        var agentId = snapshot.GetProperty("participants").EnumerateArray().Single(m => m.GetProperty("displayName").GetString() == "入会助手").GetProperty("participantId").GetGuid();
        Assert.Equal("left", await Tool("leave", new() { ["room"] = room }));
        using var rejoined = await guest.PostAsync(path + "/rejoin", null, ct);
        rejoined.EnsureSuccessStatusCode();
        using var replay = await guest.PostAsync(path + "/rejoin", null, ct);
        replay.EnsureSuccessStatusCode();
        var newRoom = await Attend();
        Assert.NotEqual(room, newRoom);
        Assert.Equal(newRoom, await Attend());

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
        var facts = await db.Set<MeetingJoinFact>().Where(f => f.MeetingId == meetingId).ToListAsync(ct);
        Assert.Equal(5, facts.Count);
        var sourceIds = facts.Select(f => f.ID).ToHashSet();
        var targets = await db.Set<WebEventTarget>().Where(e => e.MeetingId == meetingId && sourceIds.Contains(e.SourceId)).ToListAsync(ct);
        void Check(Guid subject, long revision, params (Guid Member, long Revision)[] expected)
        {
            var fact = Assert.Single(facts, f => f.ParticipantId == subject && f.MembershipRevision == revision);
            var deliveries = targets.Where(t => t.SourceId == fact.ID).ToList();
            Assert.Equal(expected.Length, deliveries.Count);
            foreach (var receiver in expected)
            {
                var delivery = Assert.Single(deliveries, t => t.ReceiverId == receiver.Member);
                Assert.Equal(receiver.Revision, delivery.MembershipRevision);
                Assert.Equal("UpdateParticipant", delivery.Type);
                Assert.Equal(subject, delivery.SubjectId);
                Assert.Equal(MeetingDeliveryId.Create(meetingId, fact.ID, receiver.Member, delivery.Type), delivery.ID);
            }
        }
        Check(creatorId, 1, (creatorId, 1));
        Check(guestId, 1, (creatorId, 1), (guestId, 1));
        Check(agentId, 1, (creatorId, 1));
        Check(guestId, 3, (creatorId, 1), (guestId, 3));
        Check(agentId, 3, (creatorId, 1), (guestId, 3));
    }

    [Fact]
    public async Task TargetWriteFailureRollsBackCreatorAndAllowsSameRequestToRetry()
    {
        using var factory = new TestApplicationFactory();
        var ct = TestContext.Current.CancellationToken;
        using var owner = factory.CreateClient();
        owner.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        await Post(owner, "/api/auth/login", new { username = "alice", password = "test-password-alice" });
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER BlockJoinTarget BEFORE INSERT ON WebEventTargets WHEN NEW.Type = 'UpdateParticipant'
            BEGIN SELECT RAISE(ABORT, 'join target write failed'); END;
            """, ct);
        var creation = new { creationRequestId = Guid.NewGuid(), name = "回滚入会事实" };
        using var rejected = await owner.PostAsJsonAsync("/api/meetings", creation, ct);
        Assert.False(rejected.IsSuccessStatusCode);
        Assert.False(await db.Set<Meeting>().AnyAsync(m => m.Name == creation.name, ct));
        Assert.False(await db.Set<MeetingJoinFact>().AnyAsync(ct));
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER BlockJoinTarget", ct);
        var result = await Post(owner, "/api/meetings", creation);
        var meetingId = result.GetProperty("meeting").GetProperty("meetingId").GetGuid();
        Assert.Equal(1, await db.Set<MeetingJoinFact>().CountAsync(f => f.MeetingId == meetingId, ct));
    }

    private static async Task<JsonElement> Post(HttpClient client, string path, object body)
    {
        var ct = TestContext.Current.CancellationToken;
        using var response = await client.PostAsJsonAsync(path, body, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }
}
