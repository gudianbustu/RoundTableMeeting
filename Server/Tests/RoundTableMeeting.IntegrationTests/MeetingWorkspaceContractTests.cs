using Microsoft.AspNetCore.Identity;
using RoundTableMeeting.Domain.Entities;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.IntegrationTests;

public sealed class MeetingWorkspaceContractTests
{
    private const string Origin = "http://localhost:5173";

    [Fact]
    public async Task CreationReplayReturnsSameRoomAndRejectsChangedName()
    {
        using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient();
        await LoginAsync(client, "alice", "test-password-alice");
        client.DefaultRequestHeaders.Add("Origin", Origin);
        var id = Guid.NewGuid();
        var payload = new { creationRequestId = id, sceneId = "meeting", name = "Modes" };
        using var created = await client.PostAsJsonAsync("/api/meetings", payload, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var result = await created.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        using var replay = await client.PostAsJsonAsync("/api/meetings", payload, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var replayed = await replay.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(result.GetProperty("meeting").GetProperty("meetingId").GetGuid(), replayed.GetProperty("meeting").GetProperty("meetingId").GetGuid());
        using var conflict = await client.PostAsJsonAsync("/api/meetings", payload with { name = "Other room" }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
    }

    [Fact]
    public async Task TwoAccountsCanCreateJoinAndDeleteMeeting()
    {
        using var factory = new TestApplicationFactory();
        using var alice = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        using var bob = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        await LoginAsync(alice, "alice", "test-password-alice");
        await LoginAsync(bob, "bob", "test-password-bob");

        using var create = JsonPost("/api/meetings", new { creationRequestId = Guid.NewGuid(), sceneId = "meeting", name = "Architecture", description = "Review" });
        var created = await alice.SendAsync(create, TestContext.Current.CancellationToken);
        var createBody = await created.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.NotNull(created.Headers.Location);
        var meetingId = createBody.GetProperty("meeting").GetProperty("meetingId").GetGuid();
        var meetingCode = createBody.GetProperty("invitation").GetProperty("meetingCode").GetString();
        Assert.True(Guid.TryParseExact(meetingCode, "D", out _));
        Assert.True(createBody.GetProperty("meeting").GetProperty("permissions").GetProperty("canInvite").GetBoolean());
        using var outsiderInvitation = JsonPost($"/api/meetings/{meetingId}/invitation", null);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.SendAsync(outsiderInvitation, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(1, createBody.GetProperty("meeting").GetProperty("participants").GetArrayLength());
        var meetingList = await alice.GetFromJsonAsync<JsonElement[]>("/api/meetings", cancellationToken: TestContext.Current.CancellationToken);
        var list = Assert.IsType<JsonElement[]>(meetingList);
        Assert.Single(list);
        Assert.Equal(meetingId, list[0].GetProperty("meetingId").GetGuid());

        using var preview = JsonPost("/api/meetings/join/preview", new { meetingCode });
        Assert.Equal(HttpStatusCode.OK, (await bob.SendAsync(preview, TestContext.Current.CancellationToken)).StatusCode);
        using var join = JsonPost("/api/meetings/join", new { meetingCode, displayName = "Bob at table" });
        var joined = await bob.SendAsync(join, TestContext.Current.CancellationToken);
        var joinBody = await joined.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        Assert.Equal(2, joinBody.GetProperty("participants").GetArrayLength());
        Assert.False(joinBody.TryGetProperty("meetingCode", out _));
        Assert.True(joinBody.GetProperty("permissions").GetProperty("canInvite").GetBoolean());
        Assert.False(joinBody.GetProperty("permissions").GetProperty("canDelete").GetBoolean());
        var details = await bob.GetFromJsonAsync<JsonElement>($"/api/meetings/{meetingId}", cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(details.GetProperty("permissions").GetProperty("canInvite").GetBoolean());

        using var invitation = JsonPost($"/api/meetings/{meetingId}/invitation", null);
        var invitationResponse = await bob.SendAsync(invitation, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, invitationResponse.StatusCode);
        Assert.True(invitationResponse.Headers.CacheControl?.NoStore);
        Assert.Equal(meetingCode, (await invitationResponse.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken)).GetProperty("meetingCode").GetString());
        using var missingOperation = JsonPost($"/api/meetings/{meetingId}/deletion", new { confirmationName = "Architecture" });
        Assert.Equal(HttpStatusCode.BadRequest, (await alice.SendAsync(missingOperation, TestContext.Current.CancellationToken)).StatusCode);

        using var deniedDeletion = JsonPost($"/api/meetings/{meetingId}/deletion", new { confirmationName = "Architecture", operationId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Forbidden, (await bob.SendAsync(deniedDeletion, TestContext.Current.CancellationToken)).StatusCode);

        using var deletion = JsonPost($"/api/meetings/{meetingId}/deletion", new { confirmationName = "Architecture", operationId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Accepted, (await alice.SendAsync(deletion, TestContext.Current.CancellationToken)).StatusCode);
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var response = await bob.GetAsync($"/api/meetings/{meetingId}", TestContext.Current.CancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) break;
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/meetings/{meetingId}", TestContext.Current.CancellationToken)).StatusCode);
        using var deletedInvitation = JsonPost($"/api/meetings/{meetingId}/invitation", null);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.SendAsync(deletedInvitation, TestContext.Current.CancellationToken)).StatusCode);
        using var oldCode = JsonPost("/api/meetings/join/preview", new { meetingCode });
        Assert.Equal(HttpStatusCode.NotFound, (await bob.SendAsync(oldCode, TestContext.Current.CancellationToken)).StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
    }

    [Fact]
    public async Task InvalidGuidIsHiddenAndJoinRequestsAreRateLimitedAfterAuthentication()
    {
        using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        await LoginAsync(client, "alice", "test-password-alice");
        for (var index = 0; index < 30; index++)
        {
            using var request = JsonPost("/api/meetings/join/preview", new { meetingCode = "not-a-guid" });
            Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode);
        }
        using var limited = JsonPost("/api/meetings/join/preview", new { meetingCode = "not-a-guid" });
        var response = await client.SendAsync(limited, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("Retry-After", out var values));
        Assert.True(int.Parse(values.Single()) >= 1);
        Assert.Equal("meeting_join_rate_limited", (await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task OpenApiDeclaresRetryAfterForRateLimitedOperations()
    {
        using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json", cancellationToken: TestContext.Current.CancellationToken);
        var paths = document.GetProperty("paths");
        foreach (var path in new[] { "/api/meetings/join", "/api/meetings/join/preview" })
        {
            var headers = paths.GetProperty(path).GetProperty("post").GetProperty("responses").GetProperty("429").GetProperty("headers");
            Assert.True(headers.TryGetProperty("Retry-After", out _));
        }
        Assert.False(paths.TryGetProperty("/api/meetings/{meetingId}/messages", out _));
        Assert.False(paths.TryGetProperty("/api/meetings/{meetingId}/attachments", out _));
        Assert.False(paths.GetProperty("/api/meetings").GetProperty("post").GetProperty("responses").TryGetProperty("429", out _));
        Assert.True(paths.GetProperty("/api/meetings/{meetingId}/deletion").GetProperty("post").GetProperty("responses").TryGetProperty("409", out _));
        Assert.False(paths.GetProperty("/api/meetings/{meetingId}").GetProperty("get").GetProperty("responses").TryGetProperty("409", out _));
    }

    [Fact]
    public async Task UpgradedAccountKeepsRoomAndDeliveryAndCanCreateAndDeleteRooms()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new TestApplicationFactory();
        var options = new DbContextOptionsBuilder<RoundTableMeetingDbContext>()
            .UseSqlite($"Data Source={factory.DatabasePath};Foreign Keys=True;Pooling=False").Options;
        var now = DateTimeOffset.UtcNow;
        var account = UserAccount.Create("upgrade-owner", "Upgrade Owner");
        const string password = "Original-fixture-password";
        account.InitializePasswordHash(new PasswordHasher<UserAccount>().HashPassword(account, password));
        var room = Meeting.Create("Existing room", null, account.ID, now);
        var member = MeetingParticipant.CreateHuman(room.ID, account.ID, "Owner", now);
        var pending = Guid.NewGuid();
        var completed = Guid.NewGuid();
        await using (var old = new RoundTableMeetingDbContext(options))
        {
            await old.Database.MigrateAsync("20261205041654_PurgeDeletedMeetingRecords", ct);
            old.AddRange(account, room, member);
            await old.SaveChangesAsync(ct);
            var connectionId = Guid.NewGuid();
            var message = Guid.NewGuid();
            await old.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO AgentConnectionSessions(ID,MeetingId,ParticipantId,BindingVersion,ConnectionGeneration,
                    ConnectedAtUtc,CreatedAtUtc,LastActivityAtUtc,DeclaredContextCharacterLimit,McpTransportBinding,
                    RecoveryKeyHash,ReliabilityMode,State,Transport)
                VALUES ({connectionId},{room.ID},{member.ID},1,1,{now},{now},{now},100,'original-binding',
                    {new string('A', 64)},'explicit_ack_v1','Activating','mcp-streamable-http');
                INSERT INTO AgentContextCursors(ID,ActivityChangedAtUtc,ActivityRevision,AllocatedThroughSequence,
                    ConnectionGeneration,CurrentConnectionId,DeliveredThroughSequence,FirstJoinSnapshotSequence,
                    MeetingId,ParticipantId,RequiredReliabilityMode,UpdatedAtUtc)
                VALUES ({Guid.NewGuid()},{now},2,3,1,{connectionId},1,1,{room.ID},{member.ID},'explicit_ack_v1',{now});
                INSERT INTO AgentRecoveryOperations(ID,MeetingId,ParticipantId,OperationKind,OperationId,RequestFingerprint,
                    NormalizedDisplayName,ResultConnectionId,ResultConnectionGeneration,ResultBindingVersion,TargetTransportBinding,CreatedAtUtc)
                VALUES ({Guid.NewGuid()},{room.ID},{member.ID},'Join',{Guid.NewGuid()},{new string('B', 64)},
                    'OWNER',{connectionId},1,1,'original-binding',{now});
                INSERT INTO MeetingMessages(ID,MeetingId,Sequence,AuthorKind,AuthorDisplayName,Content,ClientSubmissionId,CreatedAtUtc)
                VALUES ({message},{room.ID},1,'System','system','obsolete',{Guid.NewGuid()},{now});
                INSERT INTO SessionInboxEntries(ID,MeetingId,ParticipantId,RemovalEpoch,MessageId,Purpose,Guide,Completed)
                VALUES ({pending},{room.ID},{member.ID},0,{message},'ActionRequired','pending guide',0),
                       ({completed},{room.ID},{member.ID},0,{message},'ActionRequired','completed guide',1);
                INSERT INTO AccountEventTargets(Position,ID,MeetingId,MembershipRevision,ParticipantId,Type,UserId)
                VALUES (10,{Guid.NewGuid()},{room.ID},1,{member.ID},'MeetingStateChanged',{account.ID}),
                       (20,{Guid.NewGuid()},{room.ID},1,{member.ID},'ShowHumanMention',{account.ID});
                """, ct);
        }

        using var client = factory.CreateClient();
        await LoginAsync(client, account.Username, password);
        var directory = await client.GetFromJsonAsync<JsonElement[]>("/api/meetings", ct);
        Assert.Equal(room.ID, Assert.Single(directory!).GetProperty("meetingId").GetGuid());
        await using var db = new RoundTableMeetingDbContext(options);
        Assert.Equal(account.PasswordHash, (await db.UserAccounts.SingleAsync(u => u.ID == account.ID, ct)).PasswordHash);
        Assert.Equal(member.ID, (await db.MeetingParticipants.SingleAsync(m => m.MeetingId == room.ID, ct)).ID);
        var cursor = await db.AgentContextCursors.SingleAsync(ct);
        Assert.Equal(2, cursor.ActivityRevision);
        Assert.Equal(cursor.CurrentConnectionId, (await db.AgentRecoveryOperations.SingleAsync(ct)).ResultConnectionId);
        Assert.Equal("original-binding", (await db.AgentConnectionSessions.SingleAsync(ct)).McpTransportBinding);
        var entries = await db.Set<SessionInboxEntry>().ToDictionaryAsync(e => e.ID, ct);
        Assert.Equal("pending guide", entries[pending].Guide);
        Assert.False(entries[pending].Completed);
        Assert.True(entries[completed].Completed);
        Assert.Equal(10, (await db.Set<AccountEventTarget>().SingleAsync(e => e.MeetingId == room.ID, ct)).Position);
        Assert.Equal(20, await db.Database.SqlQueryRaw<long>("SELECT seq AS Value FROM sqlite_sequence WHERE name = 'AccountEventTargets'").SingleAsync(ct));
        Assert.Equal(0, await db.Database.SqlQueryRaw<long>("SELECT count(*) AS Value FROM sqlite_schema WHERE name IN ('MeetingMessages','AgentInboxStarts','MeetingDiscussionTurns','MeetingAttachments')").SingleAsync(ct));

        using var create = JsonPost("/api/meetings", new { creationRequestId = Guid.NewGuid(), sceneId = "meeting", name = "After upgrade" });
        using var created = await client.SendAsync(create, ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
        var newId = body.GetProperty("meeting").GetProperty("meetingId").GetGuid();
        foreach (var (id, name) in new[] { (room.ID, room.Name), (newId, "After upgrade") })
        {
            using var delete = JsonPost($"/api/meetings/{id}/deletion", new { confirmationName = name, operationId = Guid.NewGuid() });
            Assert.Equal(HttpStatusCode.Accepted, (await client.SendAsync(delete, ct)).StatusCode);
            for (var i = 0; i < 100 && await db.Meetings.AnyAsync(m => m.ID == id, ct); i++)
                await Task.Delay(50, ct);
            Assert.False(await db.Meetings.AnyAsync(m => m.ID == id, ct));
        }
        Assert.Empty(await db.Set<SessionInboxEntry>().ToArrayAsync(ct));
        Assert.True(await db.UserAccounts.AnyAsync(u => u.ID == account.ID, ct));
        Assert.Equal(0, await db.Database.SqlQueryRaw<long>("SELECT count(*) AS Value FROM pragma_foreign_key_check").SingleAsync(ct));
    }

    private static async Task LoginAsync(HttpClient client, string username, string password)
    {
        using var request = JsonPost("/api/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
    }

    private static HttpRequestMessage JsonPost(string path, object? value)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.TryAddWithoutValidation("Origin", Origin);
        if (value is not null) request.Content = JsonContent.Create(value);
        return request;
    }
}
