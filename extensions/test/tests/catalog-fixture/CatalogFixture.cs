using System.Text.Json;
using RoundTableMeeting.Scene.Sdk;

namespace CatalogFixture;

public sealed class LargeCatalog : ISceneExtension
{
    public IReadOnlyList<SceneTool> Tools { get; } = Enumerable.Range(1, 200)
        .Select(i => new SceneTool($"catalog_{i}", $"Read value {i}",
            JsonSerializer.SerializeToElement(new { type = "object", properties = new { } })))
        .ToArray();

    public object Invoke(SceneContext context, string action, JsonElement input) => new { action };
    public IReadOnlyList<SceneDelivery> Pending() => [];
    public void Initialize(string root) { }
    public void Notify(SceneNotice notice) { }
    public void Acknowledge(Guid eventId) { }
    public void Dispose() { }
}
