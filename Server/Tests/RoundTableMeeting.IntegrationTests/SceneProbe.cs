using System.Collections.Concurrent;
using System.Text.Json;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.IntegrationTests;

internal sealed class SceneProbe : ISceneExtension
{
    public ConcurrentQueue<SceneNotice> Notices { get; } = new();
    public bool RejectChanges { get; set; }
    public Action<SceneContext>? OnInvoke { get; set; }
    public IReadOnlyList<SceneTool> Tools => [];
    public void Initialize(string root) { }
    public void Dispose() { }

    public void Notify(SceneNotice notice)
    {
        if (RejectChanges) throw new IOException("模拟扩展库不可用");
        Notices.Enqueue(notice);
    }

    public object Invoke(SceneContext context, string action, JsonElement input)
    {
        OnInvoke?.Invoke(context);
        return new { action };
    }
}
