using System.Reflection;
using System.Collections.Concurrent;
using RoundTableMeeting.Market.Worker;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.RegularExpressions;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.Scenes;

/// <summary>加载可信安装包，并隔离各扩展的依赖和启动故障。</summary>
internal sealed class SceneCatalog : IDisposable
{
    internal sealed record Entry(string Id, string Name, string Version, string[] Tags, string Client, ISceneExtension Extension, string? Reminder);
    internal readonly ConcurrentDictionary<string,Entry> Entries = new(StringComparer.Ordinal);
    internal readonly ConcurrentDictionary<string,string> Failures = new(StringComparer.Ordinal);
    internal string Root { get; }
    // 先封闭建房与选择入口，再等待已有场景调用和后台交接排空。
    internal SceneTraffic Admission { get; } = new();
    internal SceneTraffic Traffic { get; } = new();
    internal ConcurrentDictionary<string, string> Origins { get; } = new(StringComparer.Ordinal);
    internal string SelectionKey(string id) => Origins.TryGetValue(id, out var origin) ? $"{id}@{origin}" : id;
    internal string Revision(Entry entry) => Origins.TryGetValue(entry.Id, out var origin)
        ? $"{entry.Version}@{origin}" : entry.Version;
    internal Domain.Repositories.ChangeSignal Changed { get; } = new();
    internal RoundTableMeeting.RoomChat.Extension.MeetingScene Chat { get; } = new();
    private readonly ILogger<SceneCatalog> logger;

    internal SceneCatalog(string root, ILogger<SceneCatalog> logger, string chatRoot)
    {
        this.logger = logger;
        Root = root;
        Directory.CreateDirectory(chatRoot);
        Chat.Initialize(chatRoot);
        Chat.PolicyOrigin = id => Origins.GetValueOrDefault(id);
    }

    // 由启动流程先恢复未完成的安装事务，再读取本次运行的文件。
    internal void Scan(IReadOnlySet<string> excluded, IReadOnlySet<string> managed)
    {
        if (!Directory.Exists(Root)) return;
        foreach (var directory in Directory.EnumerateDirectories(Root))
            if (!excluded.Contains(Path.GetFileName(directory))) LoadDirectory(directory, managed.Contains(Path.GetFileName(directory)));
    }

    internal static ISceneExtension CreateLocal(string serverPath)
    {
        var assembly = new ExtensionLoadContext(serverPath).LoadFromAssemblyPath(serverPath);
        var type = assembly.GetExportedTypes().Single(t => !t.IsAbstract && typeof(ISceneExtension).IsAssignableFrom(t));
        return (ISceneExtension)Activator.CreateInstance(type)!;
    }

    internal void LoadDirectory(string directory, bool managed)
    {
        var key = Path.GetFileName(directory);
        Failures.TryRemove(key, out _);
        ISceneExtension? instance = null;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory,"extension.json")));
            var manifest = json.RootElement;
            var id = manifest.GetProperty("id").GetString()!;
            if (id != Path.GetFileName(directory) || !Regex.IsMatch(id,"^[a-z][a-z0-9-]*$"))
                throw new InvalidDataException("扩展目录与清单标识不匹配。");
            var client = EntryPath(directory,manifest,"client");
            string? reminder = null;
            if (manifest.TryGetProperty("reminder", out _))
            {
                try { reminder = EntryPath(directory, manifest, "reminder"); }
                catch (Exception ex) { logger.LogWarning(ex, "扩展 {Extension} 的提醒脚本不可用", id); }
            }
            var server = EntryPath(directory,manifest,"server");
            if (!managed && File.Exists(Path.Combine(directory, ".market-managed")))
                throw new InvalidDataException("市场插件的安装记录不可用。");
            instance = managed ? SceneWorker.Launch(directory, server) : CreateLocal(server);
            if (!managed) instance.Initialize(directory);
            var entry = new Entry(id,manifest.GetProperty("name").GetString()!,manifest.GetProperty("version").GetString()!,
                manifest.TryGetProperty("tags",out var tags) ? tags.Deserialize<string[]>() ?? [] : [],client,instance,reminder);
            if (!Entries.TryAdd(id,entry))
                throw new InvalidDataException("重复的扩展标识。");
            if (instance is IWorkerStatus worker)
            {
                void Exited()
                {
                    if (!Entries.TryRemove(new KeyValuePair<string,Entry>(id,entry))) return;
                    Failures[id] = "插件工作进程已退出，请检查服务端日志并重启或更新插件。";
                    logger.LogError("插件 {Id} 工作进程意外退出", id);
                    Changed.Notify();
                }
                worker.Exited += Exited;
                if (!worker.IsAlive) Exited();
            }
        }
        catch (Exception ex)
        {
            Failures[key] = ex switch
            {
                JsonException or KeyNotFoundException => "扩展清单无效或缺少必要字段。",
                FileNotFoundException => "缺少扩展清单、入口文件或依赖。",
                BadImageFormatException => "服务端程序集或目标平台不匹配。",
                InvalidDataException when instance is null => "扩展标识、入口或文件路径不符合安装要求。",
                _ => $"扩展初始化失败（{ex.GetType().Name}），请查看服务端日志。"
            };
            logger.LogError(ex,"扩展 {Directory} 启动失败",directory);
            try { instance?.Dispose(); } catch (Exception cleanup) { logger.LogWarning(cleanup,"扩展释放失败"); }
        }
    }
    private static string EntryPath(string directory, JsonElement manifest, string key)
    {
        var path = Path.GetFullPath(manifest.GetProperty(key).GetProperty("entry").GetString()!,directory);
        if (!path.StartsWith(directory+Path.DirectorySeparatorChar,StringComparison.Ordinal) || !File.Exists(path))
            throw new InvalidDataException("扩展入口不存在或越界。");
        return path;
    }
    internal void Notify(Entry entry, SceneNotice notice)
    {
        try
        {
            entry.Extension.Notify(notice);
        }
        catch (Exception ex) { logger.LogWarning(ex,"扩展 {Extension} 的 {Kind} 钩子失败",entry.Id,notice.Kind); }
    }
    /// <inheritdoc/>
    public void Dispose()
    {
        Chat.Dispose();
        foreach (var entry in Entries.Values)
            try { entry.Extension.Dispose(); } catch (Exception ex) { logger.LogWarning(ex,"扩展停止失败"); }
    }
    private sealed class ExtensionLoadContext(string assemblyPath) : AssemblyLoadContext(Path.GetFileNameWithoutExtension(assemblyPath))
    {
        private readonly AssemblyDependencyResolver resolver = new(assemblyPath);
        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name == typeof(ISceneExtension).Assembly.GetName().Name) return typeof(ISceneExtension).Assembly;
            var path = resolver.ResolveAssemblyToPath(name);
            return path == null ? null : LoadFromAssemblyPath(path);
        }
        protected override nint LoadUnmanagedDll(string name)
        {
            var path = resolver.ResolveUnmanagedDllToPath(name);
            return path == null ? 0 : LoadUnmanagedDllFromPath(path);
        }
    }
}
