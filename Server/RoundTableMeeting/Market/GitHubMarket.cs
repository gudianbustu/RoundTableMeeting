using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RoundTableMeeting.Market;

/// <summary>从公开 GitHub 仓库读取目录并下载同仓库的发布附件。</summary>
/// <param name="http">已关闭自动重定向的专用客户端。</param>
internal sealed class GitHubMarket(HttpClient http)
{
    internal async Task<MarketSource> ReadAsync(string repository, CancellationToken ct)
    {
        var (id, name) = await IdentifyAsync(repository, ct);
        using var stream = new MemoryStream();
        await FetchAsync($"https://api.github.com/repos/{name}/contents/roundtable-market.json",
            "application/vnd.github.raw+json", stream, null, ct);
        stream.Position = 0;
        return await MarketManifest.ReadAsync(stream, id, name, ct);
    }

    internal async Task DownloadAsync(MarketSource source, MarketPlugin plugin, MarketPackage package,
        string destination, CancellationToken ct)
    {
        if (!source.Plugins.Contains(plugin) || !plugin.Packages.Contains(package) ||
            !MarketManifest.IsRelease(plugin.Release) || !MarketManifest.IsAsset(package.Asset))
            throw new InvalidDataException("选择的安装包不在此市场目录中。");
        package.Verify(plugin);
        var (id, name) = await IdentifyAsync(source.Repository, ct);
        if (id != source.RepositoryId)
            throw new InvalidDataException("GitHub 仓库标识已改变，请核实插件来源。");

        using var metadata = new MemoryStream();
        await FetchAsync($"https://api.github.com/repos/{name}/releases/tags/{Uri.EscapeDataString(plugin.Release)}",
            "application/vnd.github+json", metadata, null, ct);
        using var release = JsonDocument.Parse(metadata.ToArray(), new() { AllowDuplicateProperties = false });
        var root = release.RootElement;
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean() ||
            root.GetProperty("tag_name").GetString() != plugin.Release ||
            root.GetProperty("assets").EnumerateArray().Count(a => a.GetProperty("name").GetString() == package.Asset &&
                a.GetProperty("state").GetString() == "uploaded") != 1)
            throw new InvalidDataException("无法确认正式发行附件。");
        var url = $"https://github.com/{name}/releases/download/{Uri.EscapeDataString(plugin.Release)}/{Uri.EscapeDataString(package.Asset)}";
        var temporary = $"{destination}.{Guid.NewGuid():N}.part";
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                var hash = await FetchAsync(url, "application/octet-stream", file, id, ct);
                if (!string.Equals(package.Sha256, hash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("插件包 SHA-256 与市场目录不符，已中止安装。");
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temporary, destination);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private async Task<(long Id, string Name)> IdentifyAsync(string repository, CancellationToken ct)
    {
        var name = repository?.Trim() ?? "";
        const string prefix = "https://github.com/";
        if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) name = name[prefix.Length..];
        if (name.EndsWith('/')) name = name[..^1];
        if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        if (!Regex.IsMatch(name, @"\A[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9._-]+\z") || name.EndsWith("/.") || name.EndsWith("/.."))
            throw new InvalidDataException("请提供公开 GitHub 仓库地址，例如 https://github.com/owner/repo。");

        using var stream = new MemoryStream();
        await FetchAsync($"https://api.github.com/repos/{name}", "application/vnd.github+json", stream, null, ct);
        stream.Position = 0;
        try
        {
            using var metadata = await JsonDocument.ParseAsync(stream, new() { AllowDuplicateProperties = false }, ct);
            var root = metadata.RootElement;
            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("id", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var id) && id > 0 &&
                root.TryGetProperty("full_name", out var full) && full.ValueKind == JsonValueKind.String &&
                string.Equals(full.GetString(), name, StringComparison.OrdinalIgnoreCase) &&
                (!root.TryGetProperty("private", out var hidden) || hidden.ValueKind == JsonValueKind.False))
                return (id, full.GetString()!);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("无法解析 GitHub 仓库信息。", ex);
        }
        throw new InvalidDataException("无法确认公开 GitHub 仓库身份，请核实地址。");
    }

    private async Task<string?> FetchAsync(string url, string accept, Stream output, long? releaseRepositoryId, CancellationToken ct)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            throw new InvalidDataException("无法确定 GitHub 资源地址。");
        try
        {
            while (seen.Add(uri.AbsoluteUri))
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                request.Headers.UserAgent.ParseAdd("RoundTableMeeting");
                request.Headers.Accept.ParseAdd(accept);
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
                if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                    or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
                {
                    // API 跳转可能表示仓库已转移。附件只接受携带原仓库 ID 的 GitHub 发布文件地址。
                    if (!releaseRepositoryId.HasValue || response.Headers.Location is not { IsAbsoluteUri: true } next ||
                        next.Scheme != Uri.UriSchemeHttps || !next.IsDefaultPort || next.UserInfo != "" || next.Fragment != "" ||
                        next.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com") ||
                        !next.AbsolutePath.StartsWith($"/github-production-release-asset/{releaseRepositoryId}/", StringComparison.Ordinal))
                        throw new InvalidDataException("GitHub 重定向目标不属于原仓库的发布附件。");
                    uri = next;
                    continue;
                }
                if (response.StatusCode == HttpStatusCode.NotFound && !releaseRepositoryId.HasValue &&
                    url.EndsWith("/contents/roundtable-market.json", StringComparison.Ordinal))
                    throw new InvalidDataException("该仓库尚未提供可用目录，默认分支根目录未找到 roundtable-market.json（HTTP 404）。");
                if (response.StatusCode != HttpStatusCode.OK)
                    throw new InvalidDataException($"无法读取 GitHub 资源（HTTP {(int)response.StatusCode}），请检查公开仓库、目录文件和发布附件。");
                return await CopyAsync(response.Content, output, releaseRepositoryId.HasValue, ct);
            }
            throw new InvalidDataException("GitHub 发布附件发生循环重定向。");
        }
        catch (Exception ex) when (ex is (HttpRequestException or IOException or OperationCanceledException) && !ct.IsCancellationRequested)
        {
            throw new InvalidDataException("无法获取 GitHub 资源，请检查网络和本地存储。", ex);
        }
    }

    internal static async Task<string?> CopyAsync(HttpContent content, Stream output, bool package, CancellationToken ct)
    {
        var limit = package ? MarketFiles.MaxPackageBytes : MarketFiles.MaxManifestBytes;
        var tooLarge = package ? "插件安装包超过 256 MiB。" : "GitHub 目录文件超过 4 MiB。";
        if (content.Headers.ContentLength > limit) throw new InvalidDataException(tooLarge);

        using var digest = package ? IncrementalHash.CreateHash(HashAlgorithmName.SHA256) : null;
        await using var input = await content.ReadAsStreamAsync(ct);
        var buffer = new byte[81920];
        long received = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, ct)) != 0)
        {
            received += count;
            if (received > limit) throw new InvalidDataException(tooLarge);
            digest?.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), ct);
        }
        return digest is null ? null : Convert.ToHexStringLower(digest.GetHashAndReset());
    }
}
