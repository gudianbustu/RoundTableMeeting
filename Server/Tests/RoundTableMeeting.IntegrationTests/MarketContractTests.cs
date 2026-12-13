using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RoundTableMeeting.Market;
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
        releases.Key.Dispose();
        releases.Dispose();
        root.Delete(true);
    }

    // 仅替代 GitHub 的 HTTP 响应。站点鉴权、下载校验、安装目录、DLL 加载和数据库均执行生产代码。
    private sealed class Releases : HttpMessageHandler
    {
        internal int Calls;
        internal readonly ECDsa Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        internal string Fingerprint => Convert.ToHexStringLower(SHA256.HashData(Key.ExportSubjectPublicKeyInfo()));
        internal string Version = "1.0.0";
        internal long RepositoryId = 42;
        internal byte[] Zip = [];
        internal string Hash => Convert.ToHexStringLower(SHA256.HashData(Zip));

        internal void Publish(string version)
        {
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
            var package = MarketPackage.Sign(plugin, MarketState.Platform, "lab.zip", Hash, Key);
            HttpContent body = uri.Host == "github.com" ? new ByteArrayContent(Zip) :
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
        var update = await Request(client, "/stage", new { id = "lab", version, sha256 = releases.Hash, repositoryId = 42, fingerprint = releases.Fingerprint });
        Assert.Equal(version, update.GetProperty("pending")[0].GetProperty("version").GetString());
    }

    private static JsonElement Lab(JsonElement view) =>
        view.GetProperty("installed").EnumerateArray().Single(p => p.GetProperty("id").GetString() == "lab");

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
        var source = new { repository = "someone/lab", repositoryId = 42, fingerprint = releases.Fingerprint };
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
            await Request(client, "/subscribe", new { repository = "someone/lab", repositoryId = 42, fingerprint = releases.Fingerprint });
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
        await Request(client, "/subscribe", new { repository = "someone/lab", repositoryId = 42, fingerprint = "unconfirmed" }, HttpStatusCode.BadRequest);
        await Request(client, "/subscribe", new { repository = "someone/lab", repositoryId = 42, fingerprint = releases.Fingerprint });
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
        var old = new { id = "lab", version = "2.0.0" };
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
        await Request(client, "/subscribe", new { repository = "someone/lab", repositoryId = 42, fingerprint = releases.Fingerprint });
        async Task<JsonElement> Items() =>
            (await visitor.GetFromJsonAsync<JsonElement>("/api/community", TestContext.Current.CancellationToken)).GetProperty("items");
        var entry = new { repositoryId = 42, id = "lab", fingerprint = releases.Fingerprint, version = "1.0.0", reason = "一起协作" };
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
        var source = new { repository = "someone/lab", repositoryId = 42, fingerprint = releases.Fingerprint };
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
            await Request(client, "/uninstall", new { id = "lab", version = "2.0.0" });
        }
        using (var site = Site())
        using (var factory = Connect(site))
        using (var client = factory.CreateClient())
        {
            await Login(client, "alice");
            Assert.False(Directory.Exists(Extension));
            Assert.Equal("keep", File.ReadAllText(Path.Combine(root.FullName, "market", "uninstalled", "lab", "original", "session.db")));
            releases.RepositoryId = 99;
            await Request(client, "/subscribe", new { repository = "another/lab", repositoryId = 99, fingerprint = releases.Fingerprint });
            await Request(client, "/stage", new { id = "lab", version = "3.0.0", sha256 = releases.Hash, repositoryId = 99, fingerprint = releases.Fingerprint }, HttpStatusCode.BadRequest);
        }
    }
}
