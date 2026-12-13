using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace RoundTableMeeting.Market;

/// <summary>只从市场目录读取展示信息、发布标签和附件名。仓库身份由 GitHub 确认。</summary>
internal static class MarketManifest
{
    private sealed record DirectoryIndex(string Name, string? Description, MarketPlugin[] Plugins);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static bool IsId(string id) =>
        id is not null && Regex.IsMatch(id, @"\A[a-z][a-z0-9-]*\z") &&
        !Regex.IsMatch(id, @"\A(con|prn|aux|nul|com[1-9]|lpt[1-9])\z");

    private static bool IsVersion(string version) =>
        Version.TryParse(version, out var parsed) && parsed.Build >= 0 && parsed.Revision < 0 && parsed.ToString() == version;

    private static bool IsFileName(string name) =>
        name is not null && Regex.IsMatch(name, @"\A[a-zA-Z0-9][a-zA-Z0-9._+-]*\z") && !name.Contains("..");

    internal static bool IsRelease(string name) => IsFileName(name) && !name.EndsWith('.');
    internal static bool IsAsset(string name) => IsFileName(name) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    internal static async Task<MarketSource> ReadAsync(Stream stream, long repositoryId, string repository, CancellationToken ct)
    {
        DirectoryIndex? index;
        try
        {
            index = await JsonSerializer.DeserializeAsync<DirectoryIndex>(stream, JsonOptions, ct);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"roundtable-market.json 的格式不正确，请检查字段 {ex.Path}。", ex);
        }

        if (index is null || string.IsNullOrWhiteSpace(index.Name) || index.Plugins is not { Length: > 0 })
            throw new InvalidDataException("市场目录需要名称及至少一个已签名插件。");
        string? publicKey = null;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (i, plugin) in index.Plugins.Index())
        {
            if (plugin is null || !IsId(plugin.Id) || string.IsNullOrWhiteSpace(plugin.Name))
                throw new InvalidDataException($"第 {i + 1} 个插件的标识或名称无效。");
            if (!ids.Add(plugin.Id))
                throw new InvalidDataException($"市场目录中重复声明了插件 {plugin.Id}。");
            if (!IsVersion(plugin.Version) || !IsVersion(plugin.SdkVersion))
                throw new InvalidDataException($"插件 {plugin.Id} 的版本和 SDK 版本必须为三段正式版本号。");
            if (!IsRelease(plugin.Release))
                throw new InvalidDataException($"插件 {plugin.Id} 需要有效的 Release 标签。");
            if (plugin.Tags?.Any(string.IsNullOrWhiteSpace) == true)
                throw new InvalidDataException($"插件 {plugin.Id} 的标签不能为空。");
            if (plugin.Packages is not { Length: > 0 })
                throw new InvalidDataException($"插件 {plugin.Id} 缺少安装包。");

            index.Plugins[i] = plugin with { Description = plugin.Description ?? "", Tags = plugin.Tags ?? [] };
            var platforms = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (j, package) in plugin.Packages.Index())
            {
                if (package?.Platform is null || !Regex.IsMatch(package.Platform, @"\A[a-z0-9]+(-[a-z0-9]+)*\z") ||
                    !platforms.Add(package.Platform))
                    throw new InvalidDataException($"插件 {plugin.Id} 的安装包平台无效或重复。");
                if (!IsAsset(package.Asset))
                    throw new InvalidDataException($"插件 {plugin.Id} 的附件必须是 ZIP 文件名。");
                if (package.Sha256 is not { Length: 64 } || !package.Sha256.All(char.IsAsciiHexDigit))
                    throw new InvalidDataException($"插件 {plugin.Id} 的安装包 SHA-256 无效。");
                package.Verify(index.Plugins[i]);
                publicKey ??= package.PublicKey;
                if (package.PublicKey != publicKey)
                    throw new InvalidDataException("同一仓库的全部插件安装包必须使用同一发布公钥。");
                plugin.Packages[j] = package with { Sha256 = package.Sha256.ToLowerInvariant() };
            }
        }
        return new MarketSource(repositoryId, repository, index.Name, index.Description ?? "", index.Plugins);
    }
}
