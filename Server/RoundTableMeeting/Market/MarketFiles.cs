using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.Market;

/// <summary>在场景目录扫描前切换整套代码和数据，保留初始化前的完整副本。</summary>
/// <param name="extensionRoot">宿主扫描的场景目录。</param>
/// <param name="marketRoot">同卷且位于扫描范围外的市场目录。</param>
internal sealed class MarketFiles(string extensionRoot, string marketRoot)
{
    internal const long MaxPackageBytes = 256L * 1024 * 1024;
    internal const int MaxManifestBytes = 4 * 1024 * 1024;
    private const long MaxContentBytes = 1024L * 1024 * 1024;
    private const int MaxEntries = 10_000;

    private string Transactions => Path.Combine(marketRoot, "transactions");
    private string Retained(string id) => Path.Combine(marketRoot, "uninstalled", id);

    internal void Validate(string zip, MarketPlugin plugin)
    {
        CheckId(plugin.Id);
        var scratch = Path.Combine(marketRoot, "validation", Guid.NewGuid().ToString("N"));
        try { Extract(zip, plugin, scratch); }
        finally { if (Directory.Exists(scratch)) Directory.Delete(scratch, true); }
    }

    internal void Apply(string id, string? zip, MarketPlugin? plugin, bool fresh = false)
    {
        CheckId(id);
        if ((zip is null) != (plugin is null) || (plugin is not null && plugin.Id != id))
            throw new InvalidDataException("安装包与目标插件不一致。");

        var live = Path.Combine(extensionRoot, id);
        var transaction = Path.Combine(Transactions, id);
        var incoming = Path.Combine(transaction, "incoming");
        if (Directory.Exists(transaction)) throw new InvalidDataException("插件存在未完成的安装事务。");
        Directory.CreateDirectory(extensionRoot);
        var installed = Directory.Exists(live);
        if (!installed && zip is null) throw new InvalidDataException("待卸载插件目录不存在。");
        if (installed) RejectLink(live);
        Directory.CreateDirectory(transaction);
        try
        {
            if (zip is not null)
            {
                Extract(zip, plugin!, incoming);
                var source = installed ? live : Path.Combine(Retained(id), "original");
                if (!fresh && Directory.Exists(source)) CopyData(source, incoming);
            }
            else File.WriteAllText(Path.Combine(transaction, "uninstall"), "");

            // 原目录的移动本身就是回滚标记。首次安装则先记下原本无目录。
            if (installed) Directory.Move(live, Path.Combine(transaction, "original"));
            else File.WriteAllText(Path.Combine(transaction, "new"), "");
            if (zip is not null) Directory.Move(incoming, live);
        }
        catch
        {
            Rollback(id);
            throw;
        }
    }

    internal void Rollback(string id)
    {
        CheckId(id);
        var transaction = Path.Combine(Transactions, id);
        if (!Directory.Exists(transaction)) return;
        var live = Path.Combine(extensionRoot, id);
        var original = Path.Combine(transaction, "original");
        var rejected = Path.Combine(transaction, "rejected");
        if (Directory.Exists(original) || File.Exists(Path.Combine(transaction, "new")))
        {
            if (Directory.Exists(live)) Directory.Move(live, rejected);
            if (Directory.Exists(original)) Directory.Move(original, live);
        }
        // 保留已尝试初始化的目录，避免删除部分迁移的数据。
        if (Directory.Exists(rejected)) Archive(transaction, "failed", id);
        else Directory.Delete(transaction, true);
    }

    internal void Commit(string id)
    {
        CheckId(id);
        var transaction = Path.Combine(Transactions, id);
        if (!Directory.Exists(transaction)) return;
        var retained = Retained(id);
        if (Directory.Exists(retained)) Archive(retained, "backups", id);
        if (File.Exists(Path.Combine(transaction, "uninstall")))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(retained)!);
            Directory.Move(transaction, retained);
        }
        else if (Directory.Exists(Path.Combine(transaction, "original"))) Archive(transaction, "backups", id);
        else Directory.Delete(transaction, true);
    }

    internal void Recover(Func<string, bool>? isCommitted = null)
    {
        if (!Directory.Exists(Transactions)) return;
        foreach (var directory in Directory.GetDirectories(Transactions))
        {
            RejectLink(directory);
            var id = Path.GetFileName(directory);
            if (isCommitted?.Invoke(id) == true) Commit(id);
            else Rollback(id);
        }
    }

    private void Archive(string directory, string kind, string id)
    {
        var parent = Directory.CreateDirectory(Path.Combine(marketRoot, kind, id));
        Directory.Move(directory, Path.Combine(parent.FullName, Guid.NewGuid().ToString("N")));
    }

    private static void RejectLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("插件目录或数据包含链接，不能安全迁移。");
    }

    private static void CopyData(string source, string destination, bool root = true)
    {
        RejectLink(source);
        foreach (var item in Directory.EnumerateFileSystemEntries(source))
        {
            var name = Path.GetFileName(item);
            if (root && name is "extension.json" or "client" or "server") continue;
            RejectLink(item);
            var target = Path.Combine(destination, name);
            if (Directory.Exists(item))
            {
                Directory.CreateDirectory(target);
                CopyData(item, target, false);
            }
            else File.Copy(item, target);
        }
    }

    private static void CheckId(string id)
    {
        if (!MarketManifest.IsId(id)) throw new InvalidDataException("插件标识无效。");
    }

    private static bool ValidSegment(string part) =>
        part.Length != 0 && part[^1] is not ('.' or ' ') &&
        !part.Any(c => char.IsControl(c) || "<>:\"\\|?*".Contains(c)) &&
        !Regex.IsMatch(part, @"\A(?:con|prn|aux|nul|com[1-9¹²³]|lpt[1-9¹²³]) *(?:\.|\z)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static void Extract(string zip, MarketPlugin plugin, string destination)
    {
        try
        {
            using var stream = File.OpenRead(zip);
            if (stream.Length > MaxPackageBytes)
                throw new InvalidDataException("插件 ZIP 超过 256 MiB。");
            using var package = new ZipArchive(stream, ZipArchiveMode.Read);
            if (package.Entries.Count > MaxEntries)
                throw new InvalidDataException("插件 ZIP 超过 10000 个条目。");
            Directory.CreateDirectory(destination);
            var entries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files = new HashSet<string>(StringComparer.Ordinal);
            var buffer = new byte[81920];
            long remaining = MaxContentBytes;
            foreach (var entry in package.Entries)
            {
                var directory = entry.FullName.EndsWith('/');
                var path = directory ? entry.FullName[..^1] : entry.FullName;
                var parts = path.Split('/');
                var mode = (entry.ExternalAttributes >> 16) & 0xF000;
                if (mode != 0 && mode != (directory ? 0x4000 : 0x8000) ||
                    (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("安装包中包含链接或特殊文件。");
                if (!entries.Add(path) || parts.Any(p => !ValidSegment(p)) ||
                    !(path == "extension.json" && !directory ||
                      parts[0] is "client" or "server" && (directory || parts.Length > 1)))
                    throw new InvalidDataException("安装包路径无效、重复或超出插件代码目录。");
                var target = Path.Combine(destination, path);
                if (entry.Length > remaining) throw new InvalidDataException("插件解压后超过 1 GiB。");
                if (path == "extension.json" && entry.Length > MaxManifestBytes)
                    throw new InvalidDataException("插件清单 extension.json 超过 4 MiB。");
                if (directory)
                {
                    if (entry.Length != 0) throw new InvalidDataException("安装包目录条目包含文件内容。");
                    Directory.CreateDirectory(target);
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    using var input = entry.Open();
                    using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
                    int count;
                    while ((count = input.Read(buffer)) != 0)
                    {
                        remaining -= count;
                        if (remaining < 0 || output.Position + count > entry.Length)
                            throw new InvalidDataException("插件解压长度与声明不一致或超过 1 GiB。");
                        output.Write(buffer, 0, count);
                    }
                    if (output.Position != entry.Length)
                        throw new InvalidDataException("插件解压长度与声明不一致。");
                    files.Add(path);
                }
            }
            if (!files.Contains("extension.json")) throw new InvalidDataException("缺少插件清单 extension.json。");
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(destination, "extension.json")),
                new JsonDocumentOptions { AllowDuplicateProperties = false });
            var manifest = json.RootElement;
            if (manifest.GetProperty("id").GetString() != plugin.Id ||
                manifest.GetProperty("name").GetString() != plugin.Name ||
                manifest.GetProperty("version").GetString() != plugin.Version ||
                !(manifest.TryGetProperty("tags", out var tags)
                    ? tags.Deserialize<string[]>()?.SequenceEqual(plugin.Tags) == true
                    : plugin.Tags.Length == 0))
                throw new InvalidDataException("插件清单与市场声明的标识、名称、版本或标签不一致。");

            string Entry(string key, string prefix, string suffix)
            {
                var path = manifest.GetProperty(key).GetProperty("entry").GetString();
                if (path == null || !path.StartsWith(prefix, StringComparison.Ordinal) ||
                    !path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) || !files.Contains(path))
                    throw new InvalidDataException($"插件 {key} 入口不存在或路径无效。");
                return Path.Combine(destination, path);
            }

            Entry("client", "client/", ".js");
            if (manifest.TryGetProperty("reminder", out _)) Entry("reminder", "client/", ".js");
            CheckSdk(Entry("server", "server/", ".dll"), plugin.SdkVersion);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException
            or BadImageFormatException or IOException or NotSupportedException or ArgumentException)
        {
            throw new InvalidDataException("无法读取插件压缩包、清单或服务端程序集。", error);
        }
    }

    private static void CheckSdk(string server, string version)
    {
        // 只读程序集元数据；校验期间绝不实例化插件。
        using var stream = File.OpenRead(server);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata) throw new InvalidDataException("服务端入口必须是托管程序集。");
        var metadata = pe.GetMetadataReader();
        var sdk = typeof(ISceneExtension).Assembly.GetName();
        if (metadata.IsAssembly && sdk.Version!.ToString(3) == version &&
            metadata.AssemblyReferences.Select(metadata.GetAssemblyReference)
                .Any(r => metadata.GetString(r.Name) == sdk.Name && r.Version == sdk.Version)) return;
        throw new InvalidDataException("插件服务端程序集引用的场景 SDK 与宿主或市场声明不一致。");
    }
}
