using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using RoundTableMeeting.Application.Avatars;
using RoundTableMeeting.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Repository.Sqlite.Database;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using SkiaSharp;

namespace RoundTableMeeting.IntegrationTests;

public sealed class AvatarLibraryTests
{
    private sealed class InvitationClock : Microsoft.Extensions.Internal.ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;
    }

    [Fact]
    public async Task ReadingEachGuideRenewsTemporaryInvitationForFifteenMinutes()
    {
        using var original = new TestApplicationFactory();
        var clock = new InvitationClock();
        using var factory = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Configure<Microsoft.Extensions.Caching.Memory.MemoryCacheOptions>(options => options.Clock = clock)));
        using var owner = factory.CreateClient();
        var ct = TestContext.Current.CancellationToken;
        owner.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        using var login = await owner.PostAsJsonAsync("/api/auth/login", new { username = "alice", password = "test-password-alice" }, ct);
        login.EnsureSuccessStatusCode();
        using var create = await owner.PostAsJsonAsync("/api/meetings", new { creationRequestId = Guid.NewGuid(), sceneId = "meeting", name = "临时邀请" }, ct);
        create.EnsureSuccessStatusCode();
        var meeting = (await create.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("meeting").GetProperty("meetingId").GetGuid();
        using var issue = await owner.PostAsJsonAsync($"/api/meetings/{meeting}/agent-invitations",
            new { displayName = "短码助手", avatarId = SignedAgentInvite.Avatar, temporary = true }, ct);
        issue.EnsureSuccessStatusCode();
        var ticket = (await issue.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("signedTicket").GetString();
        var path = "/agent/invite?t=" + ticket;
        using var removedStep = await owner.GetAsync(path + "&step=script", ct);
        Assert.Equal(HttpStatusCode.BadRequest, removedStep.StatusCode);
        foreach (var step in new[] { "", "&step=plugin", "&step=next" })
        {
            clock.UtcNow += TimeSpan.FromMinutes(14);
            var guide = await owner.GetStringAsync(path + step, ct);
            Assert.Contains(ticket!, guide);
        }
        foreach (var language in new[] { "en", "zh" })
        {
            var page = await owner.GetStringAsync(path + "&step=next&lang=" + language, ct);
            var prefix = $"/agent/invite/config/{language}/";
            var entry = await owner.GetStringAsync(path + "&lang=" + language, ct);
            foreach (var instructions in new[] { entry, page })
            {
                Assert.Contains(language == "zh" ? "31 分钟" : "31 minutes", instructions);
                foreach (var host in new[] { "codex", "dsh", "zcode", "antigravity", "workbuddy", "generic" })
                    Assert.Contains(prefix + host, instructions);
            }
            var url = new Uri(owner.BaseAddress!, "mcp").AbsoluteUri;
            var codex = await owner.GetStringAsync(prefix + "codex", ct);
            Assert.Equal($"[mcp_servers.roundtable]\nurl = \"{url}\"\ntool_timeout_sec = 1860", codex.ReplaceLineEndings("\n").TrimEnd());
            var dsh = await owner.GetStringAsync(prefix + "dsh", ct);
            Assert.Contains($"transport: streamable-http\n        url: \"{url}\"\n        toolCallTimeoutMs: 1860000", dsh.ReplaceLineEndings("\n"));
            foreach (var (host, address, timeout, value) in new[] {
                ("zcode", "url", "timeoutMs", 1860000), ("antigravity", "serverUrl", "timeoutSeconds", 1860),
                ("workbuddy", "url", "timeout", 1860000) })
            {
                var json = await owner.GetFromJsonAsync<JsonElement>(prefix + host, ct);
                var settings = json.GetProperty("mcpServers").GetProperty("roundtable");
                if (host == "workbuddy") Assert.Equal("streamableHttp", settings.GetProperty("type").GetString());
                Assert.Equal(url, settings.GetProperty(address).GetString());
                Assert.Equal(value, settings.GetProperty(timeout).GetInt32());
            }
            Assert.Contains(url, await owner.GetStringAsync(prefix + "generic", ct));
        }
        clock.UtcNow += TimeSpan.FromMinutes(15);
        using var expired = await owner.GetAsync(path, ct);
        Assert.Equal(HttpStatusCode.Gone, expired.StatusCode);
    }

    [Fact]
    public async Task FailedUploadRollsBackAccountSelection()
    {
        using var factory = new TestApplicationFactory();
        var ct = TestContext.Current.CancellationToken;
        var user = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<RoundTableMeetingDbContext>();
            await services.GetRequiredService<IAvatarRepository>().SetAccountAsync(user, "/original.png", ct);
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER FailAvatarInsert BEFORE INSERT ON AvatarAssets
                BEGIN SELECT RAISE(ABORT, 'avatar insert failed'); END;
                """, ct);
            await Assert.ThrowsAsync<DbUpdateException>(() =>
                services.GetRequiredService<AvatarService>().UploadAsync(user, [1], ct));
        }

        using var verification = factory.Services.CreateScope();
        var avatars = verification.ServiceProvider.GetRequiredService<IAvatarRepository>();
        Assert.Equal("/original.png", await avatars.GetAccountAsync(user, ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FreshRoomsTransportRetainsParticipantAndAvatarAfterLeaseExpiry(bool useNewInvitation)
    {
        using var original = new TestApplicationFactory();
        var clock = new ManualTimeProvider();
        using var factory = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        using var owner = factory.CreateClient();
        owner.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        (await owner.PostAsJsonAsync("/api/auth/login", new { username = "alice", password = "test-password-alice" }, cancellationToken: TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        var created = await owner.PostAsJsonAsync("/api/meetings", new { creationRequestId = Guid.NewGuid(), sceneId = "meeting", name = "头像重入" }, cancellationToken: TestContext.Current.CancellationToken);
        created.EnsureSuccessStatusCode();
        var creation = await created.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        var meetingPath = "/api/meetings/" + creation.GetProperty("meeting").GetProperty("meetingId").GetGuid();
        const string originalAvatar = "/Avatars/%E6%A8%A1%E5%9E%8B/Claude.png";
        const string newAvatar = "/Avatars/%E6%A8%A1%E5%9E%8B/GPT.png";
        async Task<string> Issue(string avatar)
        {
            var response = await owner.PostAsJsonAsync(meetingPath + "/agent-invitations", new { displayName = "Returning", avatarId = avatar }, cancellationToken: TestContext.Current.CancellationToken);
            response.EnsureSuccessStatusCode();
            var ticket = (await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken)).GetProperty("signedTicket").GetString();
            return new Uri(owner.BaseAddress!, "/agent/invite?t=" + ticket).AbsoluteUri;
        }
        var link = await Issue(originalAvatar);
        var arguments = new Dictionary<string, object?> { ["link"] = link };
        var page = await owner.GetStringAsync(link, TestContext.Current.CancellationToken);
        Assert.Contains(link, page);
        var signatureStart = link.LastIndexOf('.') + 1;
        var altered = link[..signatureStart] + (link[signatureStart] == 'A' ? 'B' : 'A') + link[(signatureStart + 1)..];
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync(altered, TestContext.Current.CancellationToken)).StatusCode);
        var initialRoster = await owner.GetFromJsonAsync<JsonElement>(meetingPath, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(initialRoster.GetProperty("participants").EnumerateArray(), p => p.GetProperty("displayName").GetString() == "Returning");
        async Task<JsonElement> AttendOnNewTransport(bool expectOnline = false, bool leave = false)
        {
            await using var client = await McpClient.CreateAsync(new HttpClientTransport(new()
            {
                Endpoint = new Uri(owner.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp
            }, factory.CreateClient()));
            var result = await client.CallToolAsync("attend", arguments);
            if (expectOnline)
            {
                Assert.True(result.IsError);
                Assert.Contains("agent_online", Assert.Single(result.Content.OfType<TextContentBlock>()).Text);
                return default;
            }
            Assert.NotEqual(true, result.IsError);
            var retry = await client.CallToolAsync("attend", arguments);
            Assert.NotEqual(true, retry.IsError);
            var room = JsonDocument.Parse(Assert.Single(result.Content.OfType<TextContentBlock>()).Text).RootElement.GetProperty("room");
            Assert.False(string.IsNullOrEmpty(room.GetString()));
            if (leave)
            {
                var departed = await client.CallToolAsync("leave", new Dictionary<string, object?> { ["room"] = room.GetString() });
                Assert.NotEqual(true, departed.IsError);
            }
            var roster = await owner.GetFromJsonAsync<JsonElement>(meetingPath);
            return Assert.Single(roster.GetProperty("participants").EnumerateArray(), x => x.GetProperty("displayName").GetString() == "Returning");
        }
        var first = await AttendOnNewTransport();
        if (useNewInvitation) arguments["link"] = await Issue(newAvatar);
        await AttendOnNewTransport(expectOnline: true);
        clock.Advance(TimeSpan.FromDays(2));
        var recovered = await AttendOnNewTransport(leave: useNewInvitation);
        if (useNewInvitation)
        {
            arguments["link"] = await Issue(originalAvatar);
            var rejoined = await AttendOnNewTransport();
            Assert.Equal(first.GetProperty("participantId").GetGuid(), rejoined.GetProperty("participantId").GetGuid());
            Assert.Equal(originalAvatar, rejoined.GetProperty("avatarUrl").GetString());
        }
        Assert.Equal(first.GetProperty("participantId").GetGuid(), recovered.GetProperty("participantId").GetGuid());
        foreach (var (seat, expectedAvatar) in new[] { (first, originalAvatar), (recovered, useNewInvitation ? newAvatar : originalAvatar) })
        {
            Assert.Equal(expectedAvatar,
                seat.TryGetProperty("avatarUrl", out var url) ? url.GetString() : null);
            Assert.Equal(0, seat.GetProperty("avatarColorSlot").GetInt32());
        }
    }

    [Fact]
    public async Task CatalogPersonalImageAndAgentInvitationKeepDistinctOwnership()
    {
        using var factory = new TestApplicationFactory();
        using var owner = factory.CreateClient();
        using var member = factory.CreateClient();
        using var outsider = factory.CreateClient();
        const string library = "/api/avatars";
        Assert.Equal(HttpStatusCode.Unauthorized, (await outsider.GetAsync(library, TestContext.Current.CancellationToken)).StatusCode);
        foreach (var (client, name) in new[] { (owner, "alice"), (member, "bob") })
        {
            client.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
            (await client.PostAsJsonAsync("/api/auth/login", new { username = name, password = "test-password-" + name }, cancellationToken: TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        }
        var initial = await member.GetFromJsonAsync<JsonElement>(library, cancellationToken: TestContext.Current.CancellationToken);
        var seedRoot = Path.Combine(AppContext.BaseDirectory, "AvatarSeed");
        var expectedCount = Directory.EnumerateFiles(seedRoot, "*.png", SearchOption.AllDirectories).Count();
        Assert.True(expectedCount > 0);
        Assert.Equal(expectedCount, initial.GetArrayLength());
        Assert.Equal(expectedCount, initial.EnumerateArray().Select(a => a.GetProperty("id").GetString()).Distinct().Count());

        using var bitmap = new SKBitmap(3, 2);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        MultipartFormDataContent Form(bool valid = true)
        {
            var body = new MultipartFormDataContent();
            body.Add(new ByteArrayContent(valid ? png.ToArray() : [0, 1, 2]), "file", "sample.png");
            body.Add(new StringContent("测试头像"), "name");
            return body;
        }
        using var deniedUpload = Form();
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsync(library, deniedUpload, TestContext.Current.CancellationToken)).StatusCode);
        using var badUpload = Form(false);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync(library, badUpload, TestContext.Current.CancellationToken)).StatusCode);
        using var catalogUpload = Form();
        using var uploaded = await owner.PostAsync(library, catalogUpload, TestContext.Current.CancellationToken);
        uploaded.EnsureSuccessStatusCode();
        var entry = await uploaded.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        var photo = entry.GetProperty("imageUrl").GetString()!;
        Assert.Equal("image/png", (await member.GetAsync(photo, TestContext.Current.CancellationToken)).Content.Headers.ContentType?.MediaType);
        using var personal = Form();
        using var mine = await member.PostAsync("/api/account/avatar", personal, TestContext.Current.CancellationToken);
        mine.EnsureSuccessStatusCode();
        var ownPhoto = (await mine.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken)).GetProperty("avatarUrl").GetString()!;
        Assert.NotEqual(photo, ownPhoto);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(ownPhoto, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(expectedCount + 1, (await member.GetFromJsonAsync<JsonElement>(library, cancellationToken: TestContext.Current.CancellationToken)).GetArrayLength());
        var me = await member.GetFromJsonAsync<JsonElement>("/api/auth/me", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(ownPhoto, me.GetProperty("avatarUrl").GetString());

        using var created = await owner.PostAsJsonAsync("/api/meetings", new { creationRequestId = Guid.NewGuid(), sceneId = "meeting", name = "头像验收" }, cancellationToken: TestContext.Current.CancellationToken);
        created.EnsureSuccessStatusCode();
        var creation = await created.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        var meeting = creation.GetProperty("meeting").GetProperty("meetingId").GetGuid();
        var code = creation.GetProperty("invitation").GetProperty("meetingCode").GetString()!;
        var path = $"/api/meetings/{meeting}";
        (await member.PostAsJsonAsync("/api/meetings/join", new { meetingCode = code, displayName = "Member" }, cancellationToken: TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync(ownPhoto, TestContext.Current.CancellationToken)).StatusCode);
        var roster = await owner.GetFromJsonAsync<JsonElement>(path, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains(roster.GetProperty("participants").EnumerateArray(), p =>
            p.GetProperty("displayName").GetString() == "Member" && p.GetProperty("avatarUrl").GetString() == ownPhoto);

        var id = entry.GetProperty("id").GetString();
        using var invitation = await owner.PostAsJsonAsync(path + "/agent-invitations", new { displayName = "AgentA", avatarId = id }, cancellationToken: TestContext.Current.CancellationToken);
        invitation.EnsureSuccessStatusCode();
        var key = (await invitation.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken)).GetProperty("signedTicket").GetString();
        await using var mcp = await McpClient.CreateAsync(new HttpClientTransport(new()
        {
            Endpoint = new Uri(owner.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp
        }, factory.CreateClient()), cancellationToken: TestContext.Current.CancellationToken);
        var attended = await mcp.CallToolAsync("attend", new Dictionary<string, object?> {
            ["link"] = new Uri(owner.BaseAddress!, "/agent/invite?t=" + key).AbsoluteUri
        }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotEqual(true, attended.IsError);
        var room = JsonDocument.Parse(Assert.Single(attended.Content.OfType<TextContentBlock>()).Text).RootElement.GetProperty("room").GetString();
        var sent = await mcp.CallToolAsync("chat_send_public_message", new Dictionary<string, object?> {
            ["room"] = room, ["clientSubmissionId"] = Guid.NewGuid(), ["content"] = "avatar history sample"
        }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotEqual(true, sent.IsError);
        // 聊天记录只保存作者身份，头像和颜色槽由当前房间成员列表提供。
        async Task<JsonElement> ReadHistoryAuthor()
        {
            var history = await MeetingHttpTestHelpers.ReadChatPageAsync(member, meeting);
            var message = Assert.Single(history.GetProperty("items").EnumerateArray(), x => x.GetProperty("content").GetString() == "avatar history sample");
            var authorId = message.GetProperty("authorParticipantId").GetGuid();
            var scene = await member.GetFromJsonAsync<JsonElement>($"/api/rooms/{meeting}/scene/members", TestContext.Current.CancellationToken);
            return Assert.Single(scene.GetProperty("members").EnumerateArray(), p => p.GetProperty("participantId").GetGuid() == authorId);
        }
        var originalAuthor = await ReadHistoryAuthor();
        Assert.Equal(photo, originalAuthor.GetProperty("avatarUrl").GetString());
        Assert.Equal(0, originalAuthor.GetProperty("avatarColorSlot").GetInt32());
        (await member.PutAsJsonAsync("/api/account/avatar", new { avatarId = id }, cancellationToken: TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        async Task<int> ReadMemberColor() =>
            (await member.GetFromJsonAsync<JsonElement>(path)).GetProperty("participants").EnumerateArray()
                .Single(p => p.GetProperty("displayName").GetString() == "Member").GetProperty("avatarColorSlot").GetInt32();
        Assert.Equal(1, await ReadMemberColor());
        (await member.PutAsJsonAsync("/api/account/avatar", new { avatarId = "/Avatars/%E6%A8%A1%E5%9E%8B/GPT.png" }, cancellationToken: TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        Assert.Equal(0, await ReadMemberColor());
        (await member.PutAsJsonAsync("/api/account/avatar", new { avatarId = id }, cancellationToken: TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        Assert.Equal(1, await ReadMemberColor());
        (await member.PutAsJsonAsync("/api/account/avatar", new { avatarId = "/Avatars/%E6%A8%A1%E5%9E%8B/GPT.png" }, cancellationToken: TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        Assert.Equal("/Avatars/%E6%A8%A1%E5%9E%8B/GPT.png", (await member.GetFromJsonAsync<JsonElement>("/api/auth/me", cancellationToken: TestContext.Current.CancellationToken)).GetProperty("avatarUrl").GetString());
        // Both participants use the migrated public upload before its group is renamed.
        (await member.PutAsJsonAsync("/api/account/avatar", new { avatarId = id }, cancellationToken: TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        (await owner.PostAsJsonAsync(library + "/groups", new { action = "renameGroup", group = "自定义", name = "公共收藏" }, cancellationToken: TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        Assert.Equal(1, await ReadMemberColor());
        var author = await ReadHistoryAuthor();
        Assert.Equal(originalAuthor.GetProperty("participantId").GetGuid(), author.GetProperty("participantId").GetGuid());
        var renamedPhoto = author.GetProperty("avatarUrl").GetString();
        Assert.Contains(Uri.EscapeDataString("公共收藏"), renamedPhoto);
        Assert.Equal(0, author.GetProperty("avatarColorSlot").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync(renamedPhoto, TestContext.Current.CancellationToken)).StatusCode);
    }
}
