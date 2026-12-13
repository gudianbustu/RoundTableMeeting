using System.Runtime.InteropServices;
using System.Text.Json;
using RoundTableMeeting.Scene.Sdk;
using RoundTableMeeting.Scenes;

namespace RoundTableMeeting.Market;

/// <summary>保存站点订阅与已批准的安装计划。运行中的场景始终由场景目录提供。</summary>
internal sealed class MarketState
{
    internal sealed record Binding(string Id, long RepositoryId, string Repository, string Name, string Version, string Sha256, string Fingerprint, bool Installed);
    internal sealed record Plan(string Id, long RepositoryId, string Repository, string Operation,
        MarketPlugin Plugin, string Platform, string Sha256, string Fingerprint, Guid Ticket, bool Drained = false);
    internal sealed record Issue(string Id, string Message);
    internal sealed record Publication(long RepositoryId, string Repository, string Fingerprint, MarketPlugin Plugin, string Reason);
    internal sealed record Review(long RepositoryId, string Fingerprint, string Id, Guid Author, bool Recommended, string Comment);
    internal sealed record Snapshot(MarketSource[] Sources, Binding[] Bindings, Plan[] Plans, Issue[] Issues,
        Publication[] Published, Review[] Reviews, string? Committed);

    internal static string Platform => RuntimeInformation.RuntimeIdentifier;
    internal static string SdkVersion => typeof(ISceneExtension).Assembly.GetName().Version!.ToString(3);
    internal string Root { get; }
    internal MarketFiles Files { get; }
    internal SemaphoreSlim Writer { get; } = new(1, 1);
    internal volatile Snapshot Current = new([], [], [], [], [], [], null);
    internal bool Faulted { get; set; }
    private string Index => Path.Combine(Root, "state.json");

    internal MarketState(SceneCatalog catalog, ILogger<MarketState> logger)
    {
        Root = Path.Combine(Path.GetDirectoryName(catalog.Root)!, "market");
        Files = new(catalog.Root, Root);
        if (!File.Exists(Index)) return;
        try
        {
            using var stream = File.OpenRead(Index);
            Current = JsonSerializer.Deserialize<Snapshot>(stream) is { Sources: not null, Bindings: not null,
                Plans: not null, Issues: not null, Published: not null, Reviews: not null } snapshot ? snapshot : throw new InvalidDataException();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "无法读取市场状态，禁止替换插件文件");
            Faulted = true;
        }
    }

    internal string Package(Guid ticket) => Path.Combine(Root, "packages", $"{ticket:N}.zip");

    // 在线写入由 Writer 串行化。先替换完整文件再交换只读快照，读市场不等待网络。
    internal void Save(Snapshot next)
    {
        if (Faulted) throw new InvalidDataException("市场状态不可用，请先检查服务端日志。");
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
