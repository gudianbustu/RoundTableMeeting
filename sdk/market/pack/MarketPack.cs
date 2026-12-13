using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using RoundTableMeeting.Market;
using RoundTableMeeting.Scene.Sdk;

internal static class MarketPack
{
    private const string IndexName = "roundtable-market.json";

    private static async Task<int> Main(string[] args)
    {
        // Windows 没有交互式控制台时默认使用 ANSI 代码页。管道中的诊断统一使用 UTF-8。
        Console.OutputEncoding = new UTF8Encoding(false);
        try
        {
            if (args is ["pack", var input, var output, var platform, var marketName, var description, var release, var key])
                await Pack(input, output, platform, marketName, description, release, key);
            else if (args is ["validate", var build, var target])
                ValidateBuild(build, target);
            else if (args is ["verify" or "verify-github", var location, var id])
                await Verify(location, id, args[0] == "verify-github");
            else throw new ArgumentException("请通过 cli.mjs 调用发布工具。");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"操作失败，{error.Message}");
            return 1;
        }
    }

    private static async Task Verify(string location, string id, bool remote)
    {
        if (!MarketManifest.IsId(id)) throw new InvalidDataException("插件标识无效。");
        var work = Directory.CreateTempSubdirectory("roundtable-verify-");
        try
        {
            using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
            var github = new GitHubMarket(http);
            var source = remote
                ? await github.ReadAsync(location, CancellationToken.None)
                : await ReadIndex(Path.Combine(location, IndexName));
            var plugin = source.Plugins.SingleOrDefault(p => p.Id == id)
                ?? throw new InvalidDataException("市场目录中未找到指定插件。");
            var files = new MarketFiles(work.FullName, work.FullName);
            foreach (var package in plugin.Packages)
            {
                var path = Path.Combine(remote ? work.FullName : location, package.Asset);
                if (remote) await github.DownloadAsync(source, plugin, package, path, CancellationToken.None);
                else
                {
                    VerifyPath(path);
                    if (Digest(path) != package.Sha256) throw new InvalidDataException("安装包 SHA-256 不匹配。");
                }
                files.Validate(path, plugin);
                Console.WriteLine($"已验证 {package.Asset}  SHA-256 {package.Sha256}");
            }
            Console.WriteLine($"发布者指纹 {source.Fingerprint}");
        }
        finally { work.Delete(true); }
    }

    private static bool ContainsPath(string directory, string path)
    {
        var relative = Path.GetRelativePath(directory, path);
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith($"..{Path.DirectorySeparatorChar}");
    }

    // 预检与正式打包共用成品检查和压缩过程。预检只读程序集元数据，不使用签名密钥。
    private static void ValidateBuild(string input, string platform)
    {
        var (files, plugin, _) = DescribeBuild(input, platform, "", "");
        var work = Directory.CreateTempSubdirectory("roundtable-check-");
        try
        {
            var zip = Path.Combine(work.FullName, "preview.zip");
            WriteBuildArchive(input, files, zip);
            new MarketFiles(input, work.FullName).Validate(zip, plugin);
            Console.WriteLine($"已校验 {plugin.Id} {plugin.Version}  SDK {plugin.SdkVersion}  {platform}");
        }
        finally { work.Delete(true); }
    }

    private static (string[] Files, MarketPlugin Plugin, string Asset) DescribeBuild(
        string input, string platform, string description, string release)
    {
        VerifyPath(input);
        var files = Inspect(new DirectoryInfo(input)).OrderBy(path => path, StringComparer.Ordinal).ToArray();
        var manifestPath = Path.Combine(input, "extension.json");
        if (new FileInfo(manifestPath).Length > MarketFiles.MaxManifestBytes)
            throw new InvalidDataException("插件清单超过 4 MiB。");
        using var json = JsonDocument.Parse(File.ReadAllText(manifestPath), new() { AllowDuplicateProperties = false });
        var manifest = json.RootElement;
        var id = manifest.GetProperty("id").GetString()!;
        var name = manifest.GetProperty("name").GetString()!;
        var version = manifest.GetProperty("version").GetString()!;
        string[] tags = manifest.TryGetProperty("tags", out var labels) ? labels.Deserialize<string[]>()! : [];
        var sdk = typeof(ISceneExtension).Assembly.GetName().Version!.ToString(3);
        var asset = $"{id}-{version}-{platform}.zip";
        if (!MarketManifest.IsId(id) || !MarketManifest.IsAsset(asset))
            throw new InvalidDataException("插件标识、版本或目标平台无效。");
        if (string.IsNullOrWhiteSpace(name) || tags == null || tags.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("插件名称和标签不能为空。");
        if (!Version.TryParse(version, out var parsed) || parsed.Build < 0 || parsed.Revision >= 0 || parsed.ToString() != version)
            throw new InvalidDataException("插件版本必须为三段正式版本号。");
        if (!Regex.IsMatch(platform, @"\A[a-z0-9]+(-[a-z0-9]+)*\z"))
            throw new InvalidDataException("插件目标平台无效。");
        if (release.Length == 0) release = $"{id}-v{version}";
        var dependencies = Path.ChangeExtension(manifest.GetProperty("server").GetProperty("entry").GetString(), ".deps.json");
        var metadata = files.SingleOrDefault(file => Path.GetRelativePath(input, file).Replace(Path.DirectorySeparatorChar, '/') == dependencies);
        if (metadata != null)
        {
            using var deps = JsonDocument.Parse(File.ReadAllText(metadata));
            var runtime = deps.RootElement.GetProperty("runtimeTarget").GetProperty("name").GetString()!;
            if (runtime.Contains('/') && runtime.Split('/').Last() != platform)
                throw new InvalidDataException("服务端目标平台与发布平台不一致。");
        }
        return (files, new MarketPlugin(id, name, description, version, tags, sdk, release, []), asset);
    }

    private static void WriteBuildArchive(string input, string[] files, string zipTemp)
    {
        using var zip = ZipFile.Open(zipTemp, ZipArchiveMode.Create);
        foreach (var file in files)
        {
            var path = Path.GetRelativePath(input, file).Replace(Path.DirectorySeparatorChar, '/');
            var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
            using var source = File.OpenRead(file);
            RejectDatabase(source);
            using var destination = entry.Open();
            CopyWithoutSecrets(source, destination);
        }
    }

    private static async Task Pack(string input, string output, string platform, string marketName, string description, string release, string keyPath)
    {
        VerifyPath(output);
        VerifyPath(keyPath);
        if (ContainsPath(input, keyPath) || ContainsPath(output, keyPath))
            throw new InvalidDataException("签名私钥必须保存在成品和发布目录之外。");
        if (ContainsPath(input, output))
            throw new InvalidDataException("发布目录不能放在成品目录内。");
        using var key = ECDsa.Create();
        var pem = File.ReadAllBytes(keyPath);
        var chars = Encoding.ASCII.GetChars(pem);
        try
        {
            if (!chars.AsSpan().StartsWith("-----BEGIN PRIVATE KEY-----")) throw new ArgumentException();
            key.ImportFromPem(chars);
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException or NotSupportedException)
        {
            throw new InvalidDataException("请提供有效的本地 P-256 私钥文件。");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pem);
            Array.Clear(chars);
        }

        var (files, plugin, asset) = DescribeBuild(input, platform, description, release);
        var id = plugin.Id;
        Directory.CreateDirectory(output);
        var index = Path.Combine(output, IndexName);
        using var writeLock = new FileStream(index + ".lock", FileMode.CreateNew, FileAccess.Write, FileShare.None, 1,
            FileOptions.DeleteOnClose);
        var target = Path.Combine(output, asset);
        VerifyPath(index);
        VerifyPath(target);
        var current = File.Exists(index) ? await ReadIndex(index) : null;
        if (current != null && current.Fingerprint != Convert.ToHexStringLower(SHA256.HashData(key.ExportSubjectPublicKeyInfo())))
            throw new InvalidDataException("签名密钥与当前市场绑定的发布公钥不一致。");
        if (marketName.Length == 0) marketName = current?.Name ?? plugin.Name;
        var plugins = current?.Plugins.ToList() ?? [];
        var previous = plugins.SingleOrDefault(p => p.Id == id);
        if (previous != null && description.Length == 0) plugin = plugin with { Description = previous.Description };

        var work = Directory.CreateTempSubdirectory("roundtable-pack-");
        var indexTemp = $"{index}.{Guid.NewGuid():N}.tmp";
        var zipTemp = $"{target}.{Guid.NewGuid():N}.tmp";
        try
        {
            WriteBuildArchive(input, files, zipTemp);
            var package = MarketPackage.Sign(plugin, platform, asset, Digest(zipTemp), key);
            var incoming = plugin with { Packages = [package] };
            if (previous == null) plugins.Add(incoming);
            else plugins[plugins.IndexOf(previous)] = Merge(previous, incoming);

            var next = JsonSerializer.Serialize(new { name = marketName, description = current?.Description ?? "", plugins },
                new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            File.WriteAllText(indexTemp, next.ReplaceLineEndings("\r\n") + "\r\n");
            var verified = await ReadIndex(indexTemp);
            new MarketFiles(input, work.FullName).Validate(zipTemp, verified.Plugins.Single(p => p.Id == id));

            var exists = File.Exists(target);
            if (exists)
            {
                if (Digest(target) != package.Sha256) throw new InvalidDataException("同名附件已存在且内容不同。");
            }
            else File.Move(zipTemp, target);
            try { File.Move(indexTemp, index, true); }
            catch
            {
                if (!exists) File.Delete(target);
                throw;
            }
            Console.WriteLine($"{asset}  SHA-256 {package.Sha256}");
            Console.WriteLine($"发布者指纹 {package.Fingerprint}");
            Console.WriteLine($"{index}  Release {plugin.Release}");
        }
        finally
        {
            File.Delete(zipTemp);
            File.Delete(indexTemp);
            work.Delete(true);
        }
    }

    private static MarketPlugin Merge(MarketPlugin previous, MarketPlugin incoming)
    {
        if (!Version.TryParse(incoming.Version, out var version) || version < Version.Parse(previous.Version))
            throw new InvalidDataException("不能降级发布，请检查版本。");
        if (previous.Version != incoming.Version) return incoming;
        if (previous.Release != incoming.Release || previous.Name != incoming.Name || previous.Description != incoming.Description ||
            !previous.Tags.SequenceEqual(incoming.Tags) || previous.SdkVersion != incoming.SdkVersion)
            throw new InvalidDataException("同版本不同平台必须使用相同的标签、名称、简介、发布标签和 SDK。");
        var package = incoming.Packages.Single();
        var existing = previous.Packages.SingleOrDefault(p => p.Platform == package.Platform);
        // ECDSA 每次签名可以不同，已发布的相同附件沿用原签名。
        if (existing != null && existing != (package with { Signature = existing.Signature }))
            throw new InvalidDataException("不能替换同版本同平台的安装包，请提升插件版本。");
        return incoming with { Packages = existing == null ? [.. previous.Packages, package] : previous.Packages };
    }

    private static async Task<MarketSource> ReadIndex(string file)
    {
        VerifyPath(file);
        await using var stream = File.OpenRead(file);
        if (stream.Length > MarketFiles.MaxManifestBytes) throw new InvalidDataException("市场目录超过 4 MiB。");
        return await MarketManifest.ReadAsync(stream, 0, "", CancellationToken.None);
    }

    private static void CopyWithoutSecrets(Stream input, Stream output)
    {
        ReadOnlySpan<byte> marker = "PRIVATE KEY-----"u8;
        Span<byte> buffer = stackalloc byte[8192];
        var tail = 0;
        int count;
        while ((count = input.Read(buffer[tail..])) > 0)
        {
            var contents = buffer[..(tail + count)];
            if (contents.IndexOf(marker) >= 0) throw new InvalidDataException("成品中含有私钥材料，禁止打包。");
            output.Write(contents[tail..]);
            tail = Math.Min(marker.Length - 1, contents.Length);
            contents[^tail..].CopyTo(buffer);
        }
    }

    private static string Digest(string file)
    {
        using var input = File.OpenRead(file);
        return Convert.ToHexStringLower(SHA256.HashData(input));
    }

    private static void RejectDatabase(FileStream source)
    {
        Span<byte> header = stackalloc byte[16];
        if (source.Length < header.Length) return;
        source.ReadExactly(header);
        if (header.SequenceEqual("SQLite format 3\0"u8))
            throw new InvalidDataException($"安装包包含数据库文件 {source.Name}。");
        source.Position = 0;
    }

    private static void VerifyPath(string path)
    {
        for (FileSystemInfo? part = new FileInfo(path); part != null; part = new DirectoryInfo(part.FullName).Parent)
            if (part.LinkTarget is not null) throw new InvalidDataException($"不能使用链接路径 {part.FullName}。");
    }

    private static IEnumerable<string> Inspect(DirectoryInfo directory, bool root = true)
    {
        foreach (var item in directory.EnumerateFileSystemInfos())
        {
            if (item.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                (root && (item is DirectoryInfo ? item.Name is not ("client" or "server") : item.Name != "extension.json")) ||
                Regex.IsMatch(item.Name, @"(^\.env($|\.)|^(\.git|node_modules|obj)$|\.(db|sqlite3?|db3)(-|$)|\.(log|pem|key|pfx|p12)$)",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                throw new InvalidDataException($"发现链接、运行数据或非发布文件 {item.FullName}，请使用干净构建目录。");
            if (item is DirectoryInfo subdirectory)
            {
                foreach (var file in Inspect(subdirectory, false)) yield return file;
            }
            else yield return item.FullName;
        }
    }
}
