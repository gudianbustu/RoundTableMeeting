using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Scenes;
using CoreDb = RoundTableMeeting.Repository.Sqlite.Database.RoundTableMeetingDbContext;
using ChatMessage = RoundTableMeeting.RoomChat.Domain.Entities.MeetingMessage;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RoundTableMeeting.Market;
using RoundTableMeeting.RoomChat.Repository.Sqlite.Database;
using RoundTableMeeting.RoomChat.Extension;
using static RoundTableMeeting.IntegrationTests.AccountSettingsContractTests;

namespace RoundTableMeeting.IntegrationTests;

public sealed class MarketContractTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("rtm-market-host-");
    private readonly Releases releases = new();
    private string Extension => Path.Combine(root.FullName, "extensions", "lab");

    public MarketContractTests() => root.CreateSubdirectory("wwwroot");

    public void Dispose()
    {
        releases.Dispose();
        root.Delete(true);
    }

    // 仅替代 GitHub 的 HTTP 响应。站点鉴权、下载校验、安装目录、DLL 加载和数据库均执行生产代码。
    private sealed class Releases : HttpMessageHandler
    {
        internal int Calls;
        internal string Version = "1.0.0";
        internal long RepositoryId = 42;
        internal byte[] Zip = [];
        internal string Hash => Convert.ToHexStringLower(SHA256.HashData(Zip));

        internal void Publish(string version)
        {
            if (Version == version && Zip.Length != 0) return;
            Version = version;
            using var data = new MemoryStream();
            using (var zip = new ZipArchive(data, ZipArchiveMode.Create, leaveOpen: true))
            {
                using (var json = zip.CreateEntry("extension.json").Open())
                    JsonSerializer.Serialize(json, new
                    {
                        id = "lab", name = "工作室", version, tags = new[] { "协作" },
                        client = new { entry = "client/index.js" }, server = new { entry = "server/lab.dll" }
                    });
                using (var script = new StreamWriter(zip.CreateEntry("client/index.js").Open())) script.Write(version);
                zip.CreateEntryFromFile(typeof(MarketTestExtension).Assembly.Location, "server/lab.dll");
            }
            Zip = data.ToArray();
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            var uri = request.RequestUri!;
            var repo = RepositoryId == 42 ? "someone/lab" : "another/lab";
            var plugin = new MarketPlugin("lab", "工作室", "", Version, ["协作"], MarketState.SdkVersion, "v" + Version, []);
            var package = new MarketPackage(MarketState.Platform, "lab.zip", Hash);
            HttpContent body = uri.Host == "github.com" ? new ByteArrayContent(Zip) :
                uri.AbsolutePath.Contains("/releases/tags/") ? JsonContent.Create(new {
                    draft = false, prerelease = false, tag_name = plugin.Release,
                    assets = new[] { new { name = package.Asset, state = "uploaded" } } }) :
                uri.AbsolutePath.EndsWith("roundtable-market.json", StringComparison.Ordinal) ?
                JsonContent.Create(new
                {
                    name = "协作", plugins = new[] { plugin with { Packages = [package] } }
                }) : JsonContent.Create(new { id = RepositoryId, full_name = repo, @private = false });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = body });
        }
    }

    private TestApplicationFactory Site() => new(Path.Combine(root.FullName, "test.db"));

    private WebApplicationFactory<Program> Connect(TestApplicationFactory factory) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton(new GitHubMarket(new HttpClient(releases, disposeHandler: false)))));

    private static async Task<JsonElement> Request(HttpClient client, string path = "", object? body = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var result = await Send(client, body == null ? HttpMethod.Get : HttpMethod.Post, "/api/market" + path, body);
        var json = await result.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(result.StatusCode == expected, $"期望 {expected}，得到 {result.StatusCode} {json}");
        return json.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(json);
    }

    private async Task Stage(HttpClient client, string version)
    {
        releases.Publish(version);
        await Request(client, "/refresh", new { repositoryId = 42 });
        var update = await Request(client, "/stage", new { id = "lab", version, sha256 = releases.Hash, repositoryId = 42 });
        Assert.Equal(version, update.GetProperty("pending")[0].GetProperty("version").GetString());
    }

    private static JsonElement Lab(JsonElement view) =>
        view.GetProperty("installed").EnumerateArray().Single(p => p.GetProperty("id").GetString() == "lab");
    [Fact]
    public void ChatCompensationIsInstanceBoundAndCanReplayAfterLostAcknowledgement()
    {
        var directory = root.CreateSubdirectory("chat").FullName;
        using var chat = new MeetingScene { PolicyOrigin = _ => "42:original" };
        chat.Initialize(directory);
        var database = new MeetingDatabase(directory);
        var room = Guid.NewGuid();
        var generation = Guid.NewGuid();
        var message = Guid.NewGuid();
        var job = new MeetingDispatch { Room = room, Generation = generation, MessageId = message,
            RoutingJson = JsonSerializer.Serialize(new { PolicyId = "lab", Origin = "42:original", Actor = Guid.NewGuid(),
                IsCreator = false, Agents = new Dictionary<Guid,long>(), Members = Array.Empty<object>(),
                Message = new { Mentions = Array.Empty<Guid>(), FreeDiscussion = false, GroupMention = false } }) };
        var reminder = new MeetingDispatch { Room = room, Generation = generation, MessageId = message,
            DesktopNotification = true, Recipient = Guid.NewGuid() };
        using (var db = database.Open())
        {
            db.AddRange(job, reminder);
            db.SaveChanges();
        }
        var jobs = chat.InspectPolicies("lab", "42:original");
        Assert.Single(jobs);
        Assert.Equal(1, chat.PendingPolicyCounts()["lab"]);
        Assert.Throws<InvalidDataException>(() => chat.InspectPolicies("lab", "99:next"));
        var ticket = Guid.NewGuid();
        chat.RetirePolicies("lab", "42:original", ticket, jobs);
        chat.RetirePolicies("lab", "42:original", ticket, jobs);
        chat.PolicyOrigin = _ => "99:next";
        chat.RoutePending(_ => throw new InvalidOperationException("新源不应处理旧任务"), ex => throw ex);
        Assert.Empty(chat.PendingPolicyCounts());
        using var verify = database.Open();
        Assert.True(verify.Set<MeetingDispatch>().Single(d => d.Id == job.Id).HandedOff);
        Assert.False(verify.Set<MeetingDispatch>().Single(d => d.Id == reminder.Id).HandedOff);
    }

    [Fact]
    public void BatchRetirementRollsBackAfterFirstSqlUpdateAndRetriesOnce()
    {
        var directory = root.CreateSubdirectory("batch-chat").FullName;
        using var chat = new MeetingScene { PolicyOrigin = _ => "42:original" };
        chat.Initialize(directory);
        var database = new MeetingDatabase(directory);
        var ticket = Guid.NewGuid();
        var room = Guid.NewGuid();
        var generation = Guid.NewGuid();
        MeetingDispatch Job() => new()
        {
            Room = room, Generation = generation, MessageId = Guid.NewGuid(),
            RoutingJson = JsonSerializer.Serialize(new { PolicyId = "lab", Origin = "42:original", Actor = Guid.NewGuid(),
                IsCreator = false, Agents = new Dictionary<Guid, long>(), Members = Array.Empty<object>(),
                Message = new { Mentions = Array.Empty<Guid>(), FreeDiscussion = false, GroupMention = false } })
        };
        var first = Job();
        var second = Job();
        var reminder = new MeetingDispatch { Room = room, Generation = generation, MessageId = first.MessageId,
            DesktopNotification = true, Recipient = Guid.NewGuid() };
        using (var db = database.Open())
        {
            db.AddRange(first, second, reminder);
            db.SaveChanges();
            // 只有同一事务内已存在第一项终态时才中止下一次实际 UPDATE。
            db.Database.ExecuteSqlRaw("""
                CREATE TRIGGER fail_second BEFORE UPDATE ON MeetingDispatches
                WHEN NEW.Skipped = 1 AND EXISTS(SELECT 1 FROM MeetingDispatches WHERE Skipped = 1)
                BEGIN SELECT RAISE(ABORT, 'second retirement failed'); END;
                """);
        }
        var jobs = chat.InspectPolicies("lab", "42:original");
        Assert.Equal(2, jobs.Length);
        var failure = Assert.Throws<DbUpdateException>(() => chat.RetirePolicies("lab", "42:original", ticket, jobs));
        Assert.Contains("second retirement failed", failure.ToString());
        using (var db = database.Open())
        {
            var rows = db.Set<MeetingDispatch>().ToDictionary(r => r.Id);
            Assert.All(rows.Values, r => Assert.False(r.HandedOff || r.Skipped));
            Assert.Equal(first.RoutingJson, rows[first.Id].RoutingJson);
            Assert.Equal(second.RoutingJson, rows[second.Id].RoutingJson);
            db.Database.ExecuteSqlRaw("DROP TRIGGER fail_second");
        }
        Assert.Equal(2, chat.PendingPolicyCounts()["lab"]);
        chat.RetirePolicies("lab", "42:original", ticket, jobs);
        chat.RetirePolicies("lab", "42:original", ticket, jobs);
        Assert.Empty(chat.PendingPolicyCounts());
        using var verify = database.Open();
        var final = verify.Set<MeetingDispatch>().ToDictionary(r => r.Id);
        Assert.False(final[reminder.Id].HandedOff || final[reminder.Id].Skipped);
        foreach (var job in jobs)
        {
            var row = final[job.Id];
            Assert.True(row.HandedOff && row.Skipped);
            Assert.Equal(ticket, JsonSerializer.Deserialize<JsonElement>(row.RoutingJson!).GetProperty("RetiredBy").GetGuid());
        }
    }

    [Fact]
    public async Task PreparedSwitchRollsBackAndCommittedSwitchFinishesOnce()
    {
        using var site = Site();
        using var factory = Connect(site);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<MarketState>();
        var replacement = scope.ServiceProvider.GetRequiredService<MarketImpact>().Replacement;
        var old = new MarketState.Binding("lab", 42, "a/lab", "测试", "1.0.0", "old", Guid.NewGuid(), false);
        var plugin = new MarketPlugin("lab", "测试", "", "2.0.0", [], MarketState.SdkVersion, "lab-v2.0.0", []);
        var ticket = Guid.NewGuid();
        var plan = new MarketState.Plan("lab", 99, "b/lab", "replace", plugin, MarketState.Platform, "new", ticket,
            ticket, Previous: old, Impact: await replacement.InspectAsync(old, TestContext.Current.CancellationToken), Outbox: "");
        var before = state.Current with { Plans = [plan], Bindings = [old] };
        state.Save(before);
        await replacement.PrepareAsync(plan);
        Assert.False(await replacement.FinishAsync(state));
        await replacement.AbortPreparedAsync(state);
        Assert.Empty(state.Current.Plans);
        Assert.Equal(old, Assert.Single(state.Current.Bindings));
        state.Save(before);
        await replacement.PrepareAsync(plan);
        var next = old with { RepositoryId = 99, Repository = "b/lab", Sha256 = "new", Instance = ticket, Installed = true };
        Directory.CreateDirectory(Extension);
        File.WriteAllText(Path.Combine(Extension, ".market-managed"), "new");
        await replacement.CommitAsync(plan, before with { Plans = [], Bindings = [next], Committed = "lab" });
        Assert.Equal(old, Assert.Single(state.Current.Bindings));
        Assert.True(await replacement.FinishAsync(state));
        Assert.False(await replacement.FinishAsync(state));
        Assert.Equal(next, Assert.Single(state.Current.Bindings));
    }


    [Fact]
    public async Task FirstLaunchStartsEmptyAndRestartsWithCurrentState()
    {
        var index = Path.Combine(root.FullName, "market", "state.json");
        Assert.False(File.Exists(index));
        using (var site = Site())
        using (var factory = Connect(site))
        using (var client = factory.CreateClient())
        {
            var state = factory.Services.GetRequiredService<MarketState>();
            Assert.False(state.Faulted);
            Assert.Empty(state.Current.Sources);
            await Login(client, "alice");
            releases.Publish("1.0.0");
            await Request(client, "/subscribe", new { repository = "someone/lab", repositoryId = 42 });
        }
        var bytes = File.ReadAllBytes(index);
        using var restart = Site();
        using var app = Connect(restart);
        using var http = app.CreateClient();
        var current = app.Services.GetRequiredService<MarketState>();
        Assert.False(current.Faulted);
        Assert.Equal(2, current.Current.Format);
        Assert.Equal(42, Assert.Single(current.Current.Sources).RepositoryId);
        Assert.Throws<InvalidDataException>(() => current.Save(current.Current with { Format = 999 }));
        Assert.Equal(bytes, File.ReadAllBytes(index));
    }

    [Theory]
    [InlineData("")]
    [InlineData(",\"Format\":0")]
    [InlineData(",\"Format\":999")]
    [InlineData(",\"Format\":2,\"Unknown\":true")]
    [InlineData(",\"Format\":999,\"Format\":2")]
    public void UnknownStateIsNeverRewrittenOrCleaned(string suffix)
    {
        var dir = root.CreateSubdirectory("market");
        var index = Path.Combine(dir.FullName, "state.json");
        var package = Path.Combine(dir.CreateSubdirectory("packages").FullName, $"{Guid.NewGuid():N}.zip");
        File.WriteAllText(package, "protected");
        var original = """{"Sources":[],"Bindings":[],"Plans":[],"Issues":[],"Published":[],"Reviews":[],"Committed":null""" + suffix + "}";
        File.WriteAllText(index, original);
        using var site = Site();
        using var factory = Connect(site);
        using var client = factory.CreateClient();
        var state = factory.Services.GetRequiredService<MarketState>();
        Assert.True(state.Faulted);
        Assert.Throws<InvalidDataException>(() => state.Save(state.Current));
        Assert.Equal(original, File.ReadAllText(index));
        Assert.Equal("protected", File.ReadAllText(package));
        Assert.Empty(dir.GetFiles("*.bak"));
    }

    [Fact]
    public async Task MissingChatJobQuarantinesOnlyItsCommittedReplacement()
    {
        var ticket = Guid.NewGuid();
        var old = new MarketState.Binding("lab", 42, "a/lab", "测试", "1.0.0", "old", Guid.NewGuid(), true);
        var next = old with { RepositoryId = 99, Repository = "b/lab", Sha256 = "new", Instance = ticket };
        var missing = new MeetingScene.PolicyJob(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), false, []);
        using (var site = Site())
        using (var factory = Connect(site))
        using (var client = factory.CreateClient())
        using (var scope = factory.Services.CreateScope())
        {
            var state = factory.Services.GetRequiredService<MarketState>();
            state.Save(state.Current with { Bindings = [old] });
            var db = scope.ServiceProvider.GetRequiredService<RoundTableMeeting.Repository.Sqlite.Database.RoundTableMeetingDbContext>();
            var payload = JsonSerializer.Serialize(new { Target = state.Current with { Bindings = new[] { next }, Committed = "lab" },
                Previous = old, Ticket = ticket, Jobs = new[] { missing } });
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO MarketSwitch (Slot, Payload) VALUES (1, {payload})", TestContext.Current.CancellationToken);
        }
        releases.Publish("1.0.0");
        ZipFile.ExtractToDirectory(new MemoryStream(releases.Zip), Extension);
        File.WriteAllText(Path.Combine(Extension, ".market-managed"), "new");
        using var restart = Site();
        using var app = Connect(restart);
        using var http = app.CreateClient();
        await Login(http, "alice");
        var catalog = app.Services.GetRequiredService<RoundTableMeeting.Scenes.SceneCatalog>();
        Assert.False(catalog.Entries.ContainsKey("lab"));
        Assert.True(catalog.Entries.ContainsKey("other"));
        Assert.True(catalog.Failures.ContainsKey("lab"));
        Assert.True(app.Services.GetRequiredService<MarketState>().Faulted);
        await Request(http);
        using var verify = app.Services.CreateScope();
        var core = verify.ServiceProvider.GetRequiredService<RoundTableMeeting.Repository.Sqlite.Database.RoundTableMeetingDbContext>();
        Assert.Equal(1, await core.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM MarketSwitch WHERE Slot=1").SingleAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReplacementPreservesCreationReceiptButNeverReactivatesOldSelection()
    {
        using var site = Site();
        using var factory = Connect(site);
        using var client = factory.CreateClient();
        await Login(client, "alice");
        releases.Publish("1.0.0");
        await Request(client, "/subscribe", new { repository = "someone/lab", repositoryId = 42 });
        await Stage(client, "1.0.0");
        async Task<JsonElement> Apply()
        {
            var ticket = (await Request(client)).GetProperty("pending")[0].GetProperty("ticket").GetGuid();
            return await Request(client, "/apply", new { id = "lab", ticket });
        }
        await Apply();
        var catalog = factory.Services.GetRequiredService<RoundTableMeeting.Scenes.SceneCatalog>();
        var creation = new { creationRequestId = Guid.NewGuid(), sceneId = catalog.SelectionKey("lab"), name = "换源回归" };
        using var created = await Send(client, HttpMethod.Post, "/api/meetings", creation);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using (await catalog.Traffic.PauseAsync(TestContext.Current.CancellationToken))
        {
            using var refused = await Send(client, HttpMethod.Post, "/api/meetings", creation);
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        }
        File.WriteAllText(Path.Combine(Extension, "old.db"), "private");
        releases.RepositoryId = 99;
        releases.Publish("2.0.0");
        await Request(client, "/subscribe", new { repository = "another/lab", repositoryId = 99 });
        var snapshot = await Request(client);
        Assert.Equal(1, Lab(snapshot).GetProperty("roomCount").GetInt32());
        var impact = snapshot.GetProperty("reservations")[0].GetProperty("impact").GetString();
        var command = new { id = "lab", version = "2.0.0", sha256 = releases.Hash, repositoryId = 99, impact };
        await Request(client, "/stage", command, HttpStatusCode.BadRequest);
        await Request(client, "/replace", command with { impact = "stale" }, HttpStatusCode.BadRequest);
        await Request(client, "/replace", command);
        var applied = Lab(await Apply());
        Assert.Equal(99, applied.GetProperty("repositoryId").GetInt64());
        Assert.Equal(0, applied.GetProperty("roomCount").GetInt32());
        Assert.False(File.Exists(Path.Combine(Extension, "old.db")));
        using var replay = await Send(client, HttpMethod.Post, "/api/meetings", creation);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        using var stale = await Send(client, HttpMethod.Post, "/api/meetings", creation with { creationRequestId = Guid.NewGuid() });
        Assert.False(stale.IsSuccessStatusCode);
        Assert.Equal(0, Lab(await Request(client)).GetProperty("roomCount").GetInt32());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplacementIsScopedAcrossRoomsAndGenerations(bool restart)
    {
        var ct = TestContext.Current.CancellationToken;
        var chat = new MeetingDatabase(Path.Combine(root.FullName, "test.db.chat"));
        var rows = new List<(Guid Room, Guid Generation, Guid Member, Guid User, long Epoch, Guid Event, Guid TaskId, Guid Message)>();
        var after = new Dictionary<Guid, Guid>();
        string selection;
        using (var site = Site())
        using (var factory = Connect(site))
        using (var client = factory.CreateClient())
        {
            await Login(client, "alice");
            releases.Publish("1.0.0");
            await Request(client, "/subscribe", new { repository = "someone/lab", repositoryId = 42 });
            await Stage(client, "1.0.0");
            async Task Apply()
            {
                var ticket = (await Request(client)).GetProperty("pending")[0].GetProperty("ticket").GetGuid();
                await Request(client, "/apply", new { id = "lab", ticket });
            }
            await Apply();
            selection = factory.Services.GetRequiredService<SceneCatalog>().SelectionKey("lab");
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CoreDb>();
            for (var i = 0; i < 3; i++)
            {
                var sceneId = i == 2 ? "other" : selection;
                using var created = await Send(client, HttpMethod.Post, "/api/meetings",
                    new { creationRequestId = Guid.NewGuid(), sceneId, name = $"换源房间{i}" });
                Assert.Equal(HttpStatusCode.Created, created.StatusCode);
                var scene = (await db.Set<RoomScene>().AsNoTracking().ToArrayAsync(ct))
                    .Single(s => !rows.Any(r => r.Room == s.MeetingId));
                var member = await db.MeetingParticipants.SingleAsync(m => m.MeetingId == scene.MeetingId && m.UserId != null, ct);
                var task = new RoomMemberTask { MeetingId = scene.MeetingId, ExtensionId = scene.ExtensionId!,
                    ParticipantId = member.ID, TaskId = Guid.NewGuid() };
                var item = new SessionInboxEntry(Guid.NewGuid(), member, "ActionRequired", "合成待办") { SceneGeneration = scene.Generation };
                db.AddRange(task, item);
                await db.SaveChangesAsync(ct);
                using var messages = chat.Open();
                var message = ChatMessage.CreateParticipant(scene.MeetingId, 1, member.ID,
                    RoundTableMeeting.RoomChat.Domain.Enums.MessageAuthorKind.Human, "alice", $"保留聊天{i}", Guid.NewGuid(), DateTimeOffset.UtcNow);
                messages.Add(message);
                await messages.SaveChangesAsync(ct);
                rows.Add((scene.MeetingId, scene.Generation, member.ID, member.UserId!.Value, member.RemovalEpoch, item.ID, task.TaskId, message.ID));
            }
            releases.RepositoryId = 99;
            await Request(client, "/subscribe", new { repository = "another/lab", repositoryId = 99 });
            async Task<string?> Preview() => (await Request(client)).GetProperty("reservations")[0].GetProperty("impact").GetString();
            var command = new { id = "lab", repositoryId = 99, version = "1.0.0", sha256 = releases.Hash, impact = await Preview() };
            var first = rows[0];
            var activities = scope.ServiceProvider.GetRequiredService<SceneActivities>();
            Assert.NotNull(await activities.Claim(new(first.Room, first.Member, first.Epoch), first.Event, ct));
            await Request(client, "/replace", command, HttpStatusCode.BadRequest);
            Assert.Empty(factory.Services.GetRequiredService<MarketState>().Current.Plans);
            await Request(client, "/replace", command with { impact = await Preview() });
            if (!restart)
            {
                await Apply();
                await Verify(factory);
            }
        }
        for (var i = 0; i < 2; i++)
        {
            using var site = Site();
            using var app = Connect(site);
            using var http = app.CreateClient();
            await Verify(app);
        }

        async Task Verify(WebApplicationFactory<Program> app)
        {
            using var scope = app.Services.CreateScope();
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<CoreDb>();
            var current = services.GetRequiredService<MarketState>().Current;
            Assert.Empty(current.Issues);
            Assert.Equal(99, Assert.Single(current.Bindings).RepositoryId);
            Assert.Empty(current.Plans);
            using var messages = chat.Open();
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var targeted = i < 2;
                var scene = await db.Set<RoomScene>().AsNoTracking().SingleAsync(s => s.MeetingId == row.Room, ct);
                Assert.Equal(targeted ? null : "other", scene.ExtensionId);
                Assert.Equal(targeted, scene.Generation != row.Generation);
                if (!after.TryAdd(row.Room, scene.Generation)) Assert.Equal(after[row.Room], scene.Generation);
                Assert.True(await db.MeetingParticipants.AnyAsync(m => m.MeetingId == row.Room && m.ID == row.Member && m.UserId == row.User, ct));
                Assert.Equal($"保留聊天{i}", (await messages.MeetingMessages.SingleAsync(m => m.ID == row.Message, ct)).Content);
                if (targeted)
                {
                    var actions = services.GetRequiredService<SceneActivities>();
                    Assert.Null(await actions.Claim(new(row.Room, row.Member, row.Epoch), row.Event, ct, allowClaimed: true));
                    await actions.Transition(row.Room, row.Member, row.Epoch, row.Event, ct);
                    var stale = await Assert.ThrowsAsync<Microsoft.AspNetCore.Http.BadHttpRequestException>(() =>
                        services.GetRequiredService<SceneRuntime>().Select(row.Room, row.User, "lab", ct, row.Generation, selection));
                    Assert.Equal(409, stale.StatusCode);
                    db.ChangeTracker.Clear();
                }
                var inbox = await db.Set<SessionInboxEntry>().AsNoTracking().SingleAsync(e => e.ID == row.Event, ct);
                Assert.Equal(i == 0, inbox.Claimed);
                Assert.Equal(targeted, inbox.Completed);
                Assert.Equal(targeted, inbox.Withdrawn);
                Assert.Equal(targeted, (await db.Set<RoomMemberTask>().SingleAsync(t => t.TaskId == row.TaskId, ct)).Completed);
            }
        }
    }

    [Fact]
    public async Task StaleUninstallCannotFollowSameVersionAcrossSources()
    {
        using var site = Site();
        using var factory = Connect(site);
        using var client = factory.CreateClient();
        await Login(client, "alice");
        releases.Publish("1.0.0");
        await Request(client, "/subscribe", new { repository = "someone/lab", repositoryId = 42 });
        await Stage(client, "1.0.0");
        async Task<JsonElement> Apply()
        {
            var ticket = (await Request(client)).GetProperty("pending")[0].GetProperty("ticket").GetGuid();
            return await Request(client, "/apply", new { id = "lab", ticket });
        }
        async Task<JsonElement> Replace(long repositoryId)
        {
            releases.RepositoryId = repositoryId;
            var impact = (await Request(client)).GetProperty("reservations")[0].GetProperty("impact").GetString();
            await Request(client, "/replace", new { id = "lab", version = "1.0.0", repositoryId, impact, sha256 = releases.Hash });
            return await Apply();
        }
        await Apply();
        var state = factory.Services.GetRequiredService<MarketState>();
        var original = new { id = "lab", version = "1.0.0", repositoryId = 42, instance = Assert.Single(state.Current.Bindings).Instance };
        releases.RepositoryId = 99;
        await Request(client, "/subscribe", new { repository = "another/lab", repositoryId = 99 });
        var second = await Replace(99);
        Assert.Equal(99, Lab(second).GetProperty("repositoryId").GetInt64());
        await Request(client, "/uninstall", original, HttpStatusCode.BadRequest);
        var returned = Lab(await Replace(42));
        var current = original with { instance = returned.GetProperty("instance").GetGuid() };
        Assert.NotEqual(original.instance, current.instance);
        await Request(client, "/uninstall", original, HttpStatusCode.BadRequest);
        await Request(client, "/uninstall", new { current.id, current.version, current.repositoryId }, HttpStatusCode.BadRequest);
        await Request(client, "/uninstall", new { current.id, current.version, current.instance }, HttpStatusCode.BadRequest);
        await Request(client, "/uninstall", current with { repositoryId = 99 }, HttpStatusCode.BadRequest);
        using var ordinary = factory.CreateClient();
        await Login(ordinary, "bob");
        await Request(ordinary, "/uninstall", current, HttpStatusCode.Forbidden);
        Assert.Empty(state.Current.Plans);
        await Request(client, "/uninstall", current);
        Assert.Equal(current.instance, Assert.Single(state.Current.Plans).Instance);
        await Apply();
        Assert.False(Directory.Exists(Extension));
    }

    [Fact]
    public async Task CancelledDrainReopensAdmission()
    {
        var traffic = new RoundTableMeeting.Scenes.SceneTraffic();
        using var reader = traffic.TryEnter();
        using var cancel = new CancellationTokenSource();
        var wait = traffic.PauseAsync(cancel.Token);
        Assert.Null(traffic.TryEnter());
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
        using var next = traffic.TryEnter();
        Assert.NotNull(next);
    }


    [Fact]
    public async Task OnlyAdministratorsCanMakeOutboundRequestsOrWrite()
    {
        using var site = Site();
        using var factory = Connect(site);
        using var client = factory.CreateClient();
        await Request(client, expected: HttpStatusCode.Unauthorized);
        await Login(client, "bob");
        Assert.False((await Request(client)).GetProperty("canManage").GetBoolean());
        foreach (var path in new[] { "/preview", "/subscribe", "/remove", "/refresh", "/stage", "/uninstall", "/cancel", "/apply", "/publish", "/unpublish" })
            await Request(client, path, new { repository = "someone/lab", repositoryId = 42 }, HttpStatusCode.Forbidden);
        Assert.Equal(0, releases.Calls);
    }

    [Fact]
    public async Task ApprovalIsBoundToSourceAndPackageAndCanBeCancelled()
    {
        using var site = Site();
        using var factory = Connect(site);
        using var client = factory.CreateClient();
        await Login(client, "alice");
        releases.Publish("1.0.0");
        var source = new { repository = "someone/lab", repositoryId = 42 };
        await Request(client, "/preview", source);
        Assert.Equal(0, (await Request(client)).GetProperty("sources").GetArrayLength());
        await Request(client, "/subscribe", source);
        await Request(client, "/stage", new { id = "lab", repositoryId = 42, version = "1.0.0", sha256 = "invalid" }, HttpStatusCode.BadRequest);
        await Stage(client, "1.0.0");
        await Request(client, "/remove", source, HttpStatusCode.BadRequest);
        var ticket = (await Request(client)).GetProperty("pending")[0].GetProperty("ticket").GetGuid();
        await Request(client, "/cancel", new { id = "lab", ticket });
        Assert.Empty(Directory.GetFiles(Path.Combine(root.FullName, "market", "packages")));
        Assert.Equal(0, (await Request(client, "/remove", source)).GetProperty("sources").GetArrayLength());
        Assert.False(Directory.Exists(Extension));
    }

    [Fact]
    public async Task StagedPackageIsVerifiedAgainAtActivation()
    {
        var db = Path.Combine(Extension, "session.db");
        using (var site = Site())
        using (var factory = Connect(site))
        using (var client = factory.CreateClient())
        {
            await Login(client, "alice");
            releases.Publish("1.0.0");
            await Request(client, "/subscribe", new { repository = "someone/lab", repositoryId = 42 });
            await Stage(client, "1.0.0");
            var install = (await Request(client)).GetProperty("pending")[0].GetProperty("ticket").GetGuid();
            await Request(client, "/apply", new { id = "lab", ticket = install });
            File.WriteAllText(db, "keep");

            async Task<Guid> ReplacePackage()
            {
                await Stage(client, "2.0.0");
                var ticket = (await Request(client)).GetProperty("pending")[0].GetProperty("ticket").GetGuid();
                var file = Path.Combine(root.FullName, "market", "packages", $"{ticket:N}.zip");
                // 追加字节不改变可解压的内容，单靠入口与清单校验无法识别。
                File.AppendAllText(file, "modified");
                return ticket;
            }
            var ticket = await ReplacePackage();
            AssertRejected(await Request(client, "/apply", new { id = "lab", ticket }));
            await ReplacePackage();
        }

        using var restart = Site();
        using var host = Connect(restart);
        using var browser = host.CreateClient();
        await Login(browser, "alice");
        AssertRejected(await Request(browser));

        void AssertRejected(JsonElement view)
        {
            Assert.Contains("SHA-256", view.GetProperty("issues")[0].GetProperty("message").GetString());
            Assert.Empty(view.GetProperty("pending").EnumerateArray());
            Assert.True(Lab(view).GetProperty("loaded").GetBoolean());
            Assert.Equal("1.0.0", Lab(view).GetProperty("version").GetString());
            Assert.Equal("keep", File.ReadAllText(db));
        }
    }

    [Fact]
    public async Task HotApplyChecksApprovalAndRestoresOldCodeAndDataWhenUpgradeFails()
    {
        using var site = Site();
        using var factory = Connect(site);
        using var client = factory.CreateClient();
        await Login(client, "alice");
        releases.Publish("1.0.0");
        await Request(client, "/subscribe", new { repository = "someone/lab", repositoryId = 43 }, HttpStatusCode.BadRequest);
        await Request(client, "/subscribe", new { repository = "someone/lab", repositoryId = 42 });
        async Task<JsonElement> Apply()
        {
            var ticket = (await Request(client)).GetProperty("pending")[0].GetProperty("ticket").GetGuid();
            return await Request(client, "/apply", new { id = "lab", ticket });
        }
        await Stage(client, "1.0.0");
        await Request(client, "/apply", new { id = "lab", ticket = Guid.NewGuid() }, HttpStatusCode.BadRequest);
        Assert.False(Directory.Exists(Extension));
        Assert.Equal("1.0.0", Lab(await Apply()).GetProperty("version").GetString());
        var db = Path.Combine(Extension, "session.db");
        File.WriteAllText(db, "persistent");
        await Stage(client, "2.0.0");
        Assert.Equal("2.0.0", Lab(await Apply()).GetProperty("version").GetString());
        await Stage(client, "3.0.0");
        var result = await Apply();
        Assert.Single(result.GetProperty("issues").EnumerateArray());
        Assert.Equal("2.0.0", Lab(result).GetProperty("version").GetString());
        Assert.Equal("persistent", File.ReadAllText(db));
        var old = new { id = "lab", version = "2.0.0", repositoryId = 42, instance = Lab(result).GetProperty("instance").GetGuid() };
        await Request(client, "/uninstall", old);
        await Apply();
        Assert.False(Directory.Exists(Extension));
    }

    [Fact]
    public async Task CommunityPublishesExplicitSnapshotsAndShowsOnlyPublicReviewFields()
    {
        using var site = Site();
        using var factory = Connect(site);
        using var client = factory.CreateClient();
        using var visitor = factory.CreateClient();
        using var reviewer = factory.CreateClient();
        await Login(client, "alice");
        await Login(reviewer, "bob");
        releases.Publish("1.0.0");
        await Request(client, "/subscribe", new { repository = "someone/lab", repositoryId = 42 });
        async Task<JsonElement> Items() =>
            (await visitor.GetFromJsonAsync<JsonElement>("/api/community", TestContext.Current.CancellationToken)).GetProperty("items");
        var entry = new { repositoryId = 42, id = "lab", version = "1.0.0", reason = "一起协作" };
        var review = new { repositoryId = 42, id = "lab", recommended = true, comment = "有用" };
        Assert.Empty((await Items()).EnumerateArray());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(visitor, HttpMethod.Post, "/api/community/review", review)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(reviewer, HttpMethod.Post, "/api/community/review", review)).StatusCode);
        await Request(client, "/publish", entry);
        releases.Publish("2.0.0");
        await Request(client, "/refresh", new { repositoryId = 42 });
        var item = Assert.Single((await Items()).EnumerateArray());
        Assert.Equal("1.0.0", item.GetProperty("version").GetString());
        Assert.True(item.GetProperty("featured").GetBoolean());
        Assert.False(item.TryGetProperty("packages", out _));
        Assert.Equal(HttpStatusCode.OK, (await Send(reviewer, HttpMethod.Post, "/api/community/review", review)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(reviewer, HttpMethod.Post, "/api/community/review", review with { recommended = false })).StatusCode);
        var shown = Assert.Single((await Items())[0].GetProperty("reviews").EnumerateArray());
        Assert.False(shown.GetProperty("recommended").GetBoolean());
        Assert.False(shown.GetProperty("mine").GetBoolean());
        Assert.DoesNotContain("author", shown.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await Send(reviewer, HttpMethod.Post, "/api/community/withdraw", review)).StatusCode);
        Assert.Empty((await Items())[0].GetProperty("reviews").EnumerateArray());
        await Request(client, "/remove", new { repositoryId = 42 });
        Assert.Empty((await Items()).EnumerateArray());
    }

    [Fact]
    public async Task RestartCommitsUpgradeRestoresFailedMigrationAndPreservesOwnershipAfterRemoval()
    {
        var source = new { repository = "someone/lab", repositoryId = 42 };
        var db = Path.Combine(Extension, "session.db");
        using (var site = Site())
        using (var factory = Connect(site))
        using (var client = factory.CreateClient())
        {
            await Login(client, "alice");
            releases.Publish("1.0.0");
            await Request(client, "/subscribe", source);
            await Stage(client, "1.0.0");
            Assert.False(Directory.Exists(Extension));
        }
        using (var site = Site())
        using (var factory = Connect(site))
        using (var client = factory.CreateClient())
        {
            await Login(client, "alice");
            Assert.True(Lab(await Request(client)).GetProperty("loaded").GetBoolean());
            File.WriteAllText(db, "keep");
            await Stage(client, "2.0.0");
            Assert.Equal("1.0.0", File.ReadAllText(Path.Combine(Extension, "client", "index.js")));
        }
        using (var site = Site())
        using (var factory = Connect(site))
        using (var client = factory.CreateClient())
        {
            await Login(client, "alice");
            Assert.Equal("2.0.0", Lab(await Request(client)).GetProperty("version").GetString());
            Assert.Equal("keep", File.ReadAllText(db));
            await Stage(client, "3.0.0");
        }
        using (var site = Site())
        using (var factory = Connect(site))
        using (var client = factory.CreateClient())
        {
            await Login(client, "alice");
            var view = await Request(client);
            Assert.Equal(1, view.GetProperty("issues").GetArrayLength());
            Assert.Equal("keep", File.ReadAllText(db));
            Assert.Equal("2.0.0", Lab(view).GetProperty("version").GetString());
            await Request(client, "/remove", source);
            Assert.True(Lab(await Request(client)).GetProperty("loaded").GetBoolean());
            await Request(client, "/uninstall", new { id = "lab", version = "2.0.0", repositoryId = 42,
                instance = Lab(view).GetProperty("instance").GetGuid() });
        }
        using (var site = Site())
        using (var factory = Connect(site))
        using (var client = factory.CreateClient())
        {
            await Login(client, "alice");
            Assert.False(Directory.Exists(Extension));
            Assert.Equal("keep", File.ReadAllText(Path.Combine(root.FullName, "market", "uninstalled", "lab", "original", "session.db")));
            releases.RepositoryId = 99;
            await Request(client, "/subscribe", new { repository = "another/lab", repositoryId = 99 });
            await Request(client, "/stage", new { id = "lab", version = "3.0.0", sha256 = releases.Hash, repositoryId = 99 }, HttpStatusCode.BadRequest);
        }
    }
}
