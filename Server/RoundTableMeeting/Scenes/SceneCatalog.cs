using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.RegularExpressions;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.Scenes;

/// <summary>加载可信安装包，并隔离各扩展的依赖和启动故障。</summary>
internal sealed class SceneCatalog : IDisposable
{
    internal sealed record Entry(string Id, string Name, string Version, string[] Tags, string Client, ISceneExtension Extension, string? Reminder);
    internal readonly Dictionary<string,Entry> Entries = new(StringComparer.Ordinal);
    internal RoundTableMeeting.RoomChat.Extension.MeetingScene Chat { get; } = new();
    private readonly ILogger<SceneCatalog> logger;

    internal SceneCatalog(string root, ILogger<SceneCatalog> logger, string chatRoot)
    {
        this.logger = logger;
        Directory.CreateDirectory(chatRoot);
        Chat.Initialize(chatRoot);
        if (!Directory.Exists(root)) return;
        foreach (var directory in Directory.EnumerateDirectories(root))
        {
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
                var assembly = new ExtensionLoadContext(server).LoadFromAssemblyPath(server);
                var type = assembly.GetExportedTypes().Single(t => !t.IsAbstract && typeof(ISceneExtension).IsAssignableFrom(t));
                instance = (ISceneExtension)Activator.CreateInstance(type)!;
                instance.Initialize(directory);
                Entries.Add(id,new(id,manifest.GetProperty("name").GetString()!,manifest.GetProperty("version").GetString()!,
                    manifest.TryGetProperty("tags",out var tags) ? tags.Deserialize<string[]>() ?? [] : [],client,instance,reminder));
            }
            catch (Exception ex)
            {
                logger.LogError(ex,"扩展 {Directory} 启动失败",directory);
                try { instance?.Dispose(); } catch (Exception cleanup) { logger.LogWarning(cleanup,"扩展释放失败"); }
            }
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
            if (entry.Extension is ISceneMeetingDiscussion && notice.Kind != "roomDeleted") Chat.Notify(notice);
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
