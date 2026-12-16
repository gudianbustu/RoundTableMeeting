using System.Runtime.InteropServices;
using System.Text.Json;
using RoundTableMeeting.Scene.Sdk;
using RoundTableMeeting.Scenes;

namespace RoundTableMeeting.Market;

/// <summary>保存站点订阅与已批准的安装计划。运行中的场景始终由场景目录提供。</summary>
internal sealed class MarketState
{
    internal sealed record Binding(string Id, long RepositoryId, string Repository, string Name, string Version, string Sha256, Guid Instance, bool Installed);
    internal sealed record Plan(string Id, long RepositoryId, string Repository, string Operation,
        MarketPlugin Plugin, string Platform, string Sha256, Guid Instance, Guid Ticket, bool Drained = false,
        Binding? Previous = null, string? Impact = null, string? Outbox = null);
    internal sealed record Issue(string Id, string Message);
    internal sealed record Publication(long RepositoryId, string Repository, MarketPlugin Plugin, string Reason);
    internal sealed record Review(long RepositoryId, string Id, Guid Author, bool Recommended, string Comment);
    internal sealed record Snapshot(MarketSource[] Sources, Binding[] Bindings, Plan[] Plans, Issue[] Issues,
        Publication[] Published, Review[] Reviews, string? Committed, int Format);

    internal static string Platform => RuntimeInformation.RuntimeIdentifier;
    internal static string SdkVersion => typeof(ISceneExtension).Assembly.GetName().Version!.ToString(3);
    internal string Root { get; }
    internal MarketFiles Files { get; }
    internal SemaphoreSlim Writer { get; } = new(1, 1);
    internal volatile Snapshot Current = new([], [], [], [], [], [], null, 2);
    internal bool Faulted { get; set; }
    private string Index => Path.Combine(Root, "state.json");

    internal MarketState(SceneCatalog catalog, ILogger<MarketState> logger)
    {
        Root = Path.Combine(Path.GetDirectoryName(catalog.Root)!, "market");
        Files = new(catalog.Root, Root);
        try
        {
            var snapshot = JsonSerializer.Deserialize<Snapshot>(File.ReadAllBytes(Index), new JsonSerializerOptions
            {
                AllowDuplicateProperties = false,
                RespectRequiredConstructorParameters = true,
                RespectNullableAnnotations = true,
                UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
            });
            Current = RequireCurrent(snapshot);
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (Exception ex)
        {
            logger.LogError(ex, "无法读取市场状态，禁止替换插件文件");
            Faulted = true;
        }
    }

    internal static Snapshot RequireCurrent(Snapshot? snapshot)
    {
        if (snapshot is not { Format: 2 } || snapshot.Sources.Any(s => s == null || s.RepositoryId <= 0) ||
            snapshot.Bindings.Any(b => b == null || !MarketManifest.IsId(b.Id) || b.RepositoryId <= 0 || b.Instance == Guid.Empty) ||
            snapshot.Plans.Any(p => p == null || !MarketManifest.IsId(p.Id) || p.RepositoryId <= 0 ||
                p.Instance == Guid.Empty || p.Ticket == Guid.Empty) ||
            snapshot.Sources.DistinctBy(s => s.RepositoryId).Count() != snapshot.Sources.Length ||
            snapshot.Bindings.DistinctBy(b => b.Id).Count() != snapshot.Bindings.Length ||
            snapshot.Plans.DistinctBy(p => p.Id).Count() != snapshot.Plans.Length)
            throw new InvalidDataException("市场状态格式或归属无效。");
        return snapshot;
    }

    internal string Package(Guid ticket) => Path.Combine(Root, "packages", $"{ticket:N}.zip");

    // 在线写入由 Writer 串行化。先替换完整文件再交换只读快照，读市场不等待网络。
    internal void Save(Snapshot next)
    {
        if (Faulted) throw new InvalidDataException("市场状态不可用，请先检查服务端日志。");
        RequireCurrent(next);
        Directory.CreateDirectory(Root);
        var temp = Path.Combine(Root, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, next);
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, Index, overwrite: true);
            Current = next;
        }
        finally { File.Delete(temp); }
    }
}
