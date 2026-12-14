using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using RoundTableMeeting.Market;

namespace RoundTableMeeting.IntegrationTests;

public sealed class GitHubMarketTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private const string Metadata = """{"id":42,"full_name":"Alice/Games","private":false}""";
    private const string Cdn = "https://release-assets.githubusercontent.com/github-production-release-asset/42/file?token=abc";
    private static readonly byte[] Archive = "mock archive"u8.ToArray();
    private static readonly string Sha = Convert.ToHexString(SHA256.HashData(Archive));
    private static readonly string Manifest = DirectoryJson(false);

    private static string DirectoryJson(bool changeKey)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var chess = new MarketPlugin("chess", "象棋", "", "1.2.3", [], "0.1.0", "chess-v1.2.3", []);
        var go = new MarketPlugin("go", "围棋", "", "0.1.0", ["棋类"], "0.1.0", "go-v0.1.0", []);
        var first = MarketPackage.Sign(chess, "linux-x64", "chess.zip", Sha, key);
        var second = MarketPackage.Sign(go, "win-x64", "go.zip", Sha, changeKey ? other : key);
        return $$"""
            {"name":"桌游","plugins":[
              {"id":"chess","name":"象棋","version":"1.2.3","sdkVersion":"0.1.0","release":"chess-v1.2.3",
               "packages":[{{JsonSerializer.Serialize(first, JsonSerializerOptions.Web)}}]},
              {"id":"go","name":"围棋","version":"0.1.0","tags":["棋类"],"sdkVersion":"0.1.0","release":"go-v0.1.0",
               "packages":[{{JsonSerializer.Serialize(second, JsonSerializerOptions.Web)}}]}
            ]}
            """;
    }

    [Theory]
    [InlineData(false, HttpStatusCode.NotFound, "HTTP 404")]
    [InlineData(true, HttpStatusCode.NotFound, "尚未提供可用目录")]
    [InlineData(true, HttpStatusCode.BadGateway, "HTTP 502")]
    [InlineData(true, null, "请检查网络")]
    public async Task OnlyMissingManifestReportsUnavailableCatalog(bool identified, HttpStatusCode? status, string message)
    {
        using var http = new HttpClient(new Handler(request =>
        {
            if (identified && request.RequestUri!.AbsolutePath == "/repos/Alice/Games") return Json(Metadata);
            return status.HasValue ? new HttpResponseMessage(status.Value) : throw new HttpRequestException();
        }));
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => new GitHubMarket(http).ReadAsync("Alice/Games", Token));
        Assert.Contains(message, error.Message);
        Assert.Equal(identified && status == HttpStatusCode.NotFound, error.Message.Contains("尚未提供可用目录", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ReadsDefaultBranchAndFetchesExactReleaseAsset()
    {
        var calls = new List<string>();
        using var http = new HttpClient(new Handler(request =>
        {
            var url = request.RequestUri!.AbsoluteUri;
            calls.Add(url);
            Assert.NotEmpty(request.Headers.UserAgent);
            if (url.EndsWith("roundtable-market.json", StringComparison.Ordinal))
                Assert.Equal("application/vnd.github.raw+json", request.Headers.Accept.Single().MediaType);
            return calls.Count switch
            {
                1 or 3 => Json(Metadata),
                2 => Json(Manifest),
                4 => Redirect(Cdn),
                5 => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Archive) },
                _ => throw new InvalidOperationException()
            };
        }));
        var market = new GitHubMarket(http);
        var source = await market.ReadAsync("https://github.com/alice/games/", Token);
        Assert.Equal(42, source.RepositoryId);
        Assert.Equal("Alice/Games", source.Repository);
        Assert.Equal("桌游", source.Name);
        Assert.Equal(["chess", "go"], source.Plugins.Select(p => p.Id));
        var plugin = source.Plugins[0];
        Assert.Empty(plugin.Tags);
        Assert.Equal("棋类", Assert.Single(source.Plugins[1].Tags));
        Assert.Equal(Sha.ToLowerInvariant(), Assert.Single(plugin.Packages).Sha256);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Convert.FromBase64String(plugin.Packages[0].PublicKey))), source.Fingerprint);
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            await market.DownloadAsync(source, plugin, plugin.Packages[0], path, Token);
            Assert.Equal(Archive, await File.ReadAllBytesAsync(path, Token));
            Assert.Equal([
                "https://api.github.com/repos/alice/games",
                "https://api.github.com/repos/Alice/Games/contents/roundtable-market.json",
                "https://api.github.com/repos/Alice/Games",
                "https://github.com/Alice/Games/releases/download/chess-v1.2.3/chess.zip",
                Cdn
            ], calls);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("https://github.com@host.test/alice/games")]
    [InlineData("https://github.com.example/alice/games")]
    [InlineData("http://github.com/alice/games")]
    [InlineData("alice/..")]
    [InlineData("alice/foo%2fbar")]
    [InlineData("alice/games?redirect=1")]
    [InlineData("https://github.com/alice/games/tree/main")]
    public async Task RejectsInvalidSourceBeforeNetwork(string input)
    {
        using var http = new HttpClient(new Handler(_ => throw new InvalidOperationException()));
        await Assert.ThrowsAsync<InvalidDataException>(() => new GitHubMarket(http).ReadAsync(input, Token));
    }

    [Theory]
    [InlineData("chess-v1.2.3", "../another")]
    [InlineData("chess.zip", "https://other.test/chess.zip")]
    [InlineData("chess.zip", "chess.tar")]
    [InlineData("1.2.3", "01.2.3")]
    [InlineData("1.2.3", "1.2.3-rc")]
    [InlineData("0.1.0", "1.0")]
    [InlineData("\"chess\"", "\"go\"")]
    [InlineData("\"chess\"", "\"com1\"")]
    [InlineData("\"chess\"", "\"../go\"")]
    [InlineData("\"name\":\"桌游\"", "\"name\":\"桌游\",\"name\":\"其他\"")]
    [InlineData("\"sha256\":\"", "\"sha256\":\"x")]
    [InlineData("\"plugins\":[", "\"plugins\":[null,")]
    [InlineData("\"packages\":[", "\"packages\":[null,")]
    [InlineData("\"signature\":\"", "\"signature\":\"x")]
    [InlineData("\"publicKey\":\"", "\"publicKey\":\"x")]
    [InlineData("chess.zip", "untrusted.zip")]
    [InlineData("chess-v1.2.3", "other-v1.2.3")]
    [InlineData("linux-x64", "linux-arm64")]
    [InlineData("棋类", "冒充")]
    [InlineData("象棋", "冒充")]
    [InlineData("1.2.3", "1.2.4")]
    [InlineData("\"sdkVersion\":\"0.1.0\"", "\"sdkVersion\":\"0.2.0\"")]
    public async Task MalformedOrAmbiguousDirectoryIsNotAccepted(string find, string replace)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Manifest.Replace(find, replace)));
        await Assert.ThrowsAsync<InvalidDataException>(() => MarketManifest.ReadAsync(stream, 42, "Alice/Games", Token));
    }

    [Fact]
    public async Task RejectsUnsignedEmptyOrMixedPublisherDirectory()
    {
        var unsigned = System.Text.Json.Nodes.JsonNode.Parse(Manifest)!;
        unsigned["plugins"]![0]!["packages"]![0]!.AsObject().Remove("signature");
        foreach (var json in new[] { DirectoryJson(true), """{"name":"空","plugins":[]}""", unsigned.ToJsonString() })
        {
            using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
            await Assert.ThrowsAsync<InvalidDataException>(() => MarketManifest.ReadAsync(stream, 42, "Alice/Games", Token));
        }
    }

    [Fact]
    public async Task RejectsTamperedDigestDescriptionAndNonP256Key()
    {
        var plugin = (await ReadSourceAsync()).Plugins[1];
        var package = plugin.Packages[0];
        var tampered = package with { Sha256 = new string('0', 64) };
        Assert.Throws<InvalidDataException>(() => tampered.Verify(plugin));
        Assert.Throws<InvalidDataException>(() => package.Verify(plugin with { Description = "被改写" }));
        Assert.Throws<InvalidDataException>(() => (package with { Signature = "" }).Verify(plugin));
        Assert.Throws<InvalidDataException>(() => (package with { PublicKey = Convert.ToBase64String(new byte[91]) }).Verify(plugin));
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        Assert.Throws<InvalidDataException>(() => MarketPackage.Sign(plugin, "win-x64", "go.zip", Sha, key));
    }

    [Fact]
    public async Task RepoIdChangeStopsBeforeDownload()
    {
        var source = await ReadSourceAsync();
        var plugin = source.Plugins[0];
        using var http = new HttpClient(new Handler(request =>
        {
            Assert.Equal("api.github.com", request.RequestUri!.Host);
            return Json(Metadata.Replace("42", "43"));
        }));
        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            new GitHubMarket(http).DownloadAsync(source, plugin, plugin.Packages[0], "", Token));
        Assert.Contains("仓库标识", error.Message);
    }

    [Theory]
    [InlineData("https://example.test/file")]
    [InlineData("https://release-assets.githubusercontent.com.example.test/github-production-release-asset/42/file")]
    [InlineData("https://release-assets.githubusercontent.com/github-production-release-asset/43/file")]
    [InlineData("http://release-assets.githubusercontent.com/github-production-release-asset/42/file")]
    [InlineData("https://release-assets.githubusercontent.com:8443/github-production-release-asset/42/file")]
    [InlineData("https://github.com/other/repo/releases/download/tag/archive.zip")]
    [InlineData(null)]
    public async Task InvalidSecondRedirectOrWrongHashNeverLeavesFiles(string? next)
    {
        var source = await ReadSourceAsync();
        var plugin = source.Plugins[0];
        var directory = Directory.CreateTempSubdirectory();
        var calls = 0;
        using var http = new HttpClient(new Handler(_ => ++calls switch
        {
            1 => Json(Metadata),
            2 => Redirect(Cdn),
            3 => next == null ? Json("tampered") : Redirect(next),
            _ => throw new InvalidOperationException()
        }));
        try
        {
            var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
                new GitHubMarket(http).DownloadAsync(source, plugin, plugin.Packages[0], Path.Combine(directory.FullName, "plugin.zip"), Token));
            Assert.Contains(next == null ? "SHA-256" : "重定向", error.Message);
            Assert.Equal(3, calls);
            Assert.Empty(directory.GetFileSystemInfos());
        }
        finally { directory.Delete(); }
    }

    [Theory]
    [InlineData(false, 4, false)]
    [InlineData(false, 4, true)]
    [InlineData(true, 256, false)]
    [InlineData(true, 256, true)]
    public async Task EnforcesLimitEvenWithoutLength(bool package, int mib, bool declared)
    {
        var length = mib * 1024 * 1024 + 1;
        var input = new GeneratedStream(length);
        using var content = new StreamContent(input);
        if (declared) content.Headers.ContentLength = length;
        else Assert.Null(content.Headers.ContentLength);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => GitHubMarket.CopyAsync(content, Stream.Null, package, Token));
        Assert.Contains($"{mib} MiB", error.Message);
        Assert.Equal(declared ? length : 0, input.Remaining);
    }

    private static async Task<MarketSource> ReadSourceAsync()
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Manifest));
        return await MarketManifest.ReadAsync(stream, 42, "Alice/Games", Token);
    }

    private static HttpResponseMessage Json(string value) => new(HttpStatusCode.OK) { Content = new StringContent(value) };
    private static HttpResponseMessage Redirect(string location) => new(HttpStatusCode.Found) { Headers = { Location = new Uri(location) } };

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    private sealed class GeneratedStream(int length) : MemoryStream
    {
        public override bool CanSeek => false;
        internal int Remaining { get; private set; } = length;
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var count = Math.Min(buffer.Length, Remaining);
            Remaining -= count;
            return ValueTask.FromResult(count);
        }
    }
}
