using System.Text.Json;
using RoundTableMeeting.Scene.Sdk;

/// <summary>向当前房间成员打招呼的示例场景。</summary>
public sealed class StarterScene : ISceneExtension
{
    /// <inheritdoc/>
    public void Initialize(string root) { }

    /// <inheritdoc/>
    public IReadOnlyList<SceneTool> Tools { get; } =
    [
        new("greet", "读取当前成员的问候语", JsonSerializer.SerializeToElement(new { type = "object" }))
    ];

    /// <inheritdoc/>
    public object Invoke(SceneContext context, string action, JsonElement input)
    {
        if (action != "greet") throw new ArgumentException("未知的场景操作。");
        var member = context.GetMembers().Single(item => item.ParticipantId == context.Actor);
        return new { message = $"你好，{member.DisplayName}！" };
    }

    /// <inheritdoc/>
    public void Notify(SceneNotice notice) { }

    /// <inheritdoc/>
    public void Dispose() { }
}
