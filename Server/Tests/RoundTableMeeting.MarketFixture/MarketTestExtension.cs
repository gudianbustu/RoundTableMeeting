using System.Text.Json;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.IntegrationTests;

/// <summary>仅依赖场景 SDK 的测试插件，覆盖工作进程通信和数据库迁移失败。</summary>
public sealed class MarketTestExtension : ISceneExtension, ISceneChatSendRule, ISceneMeetingDiscussion, ISceneWebEventSource, ISceneBinaryExtension
{
    private readonly List<SceneDelivery> deliveries = [];
    private readonly List<SceneWebEvent> web = [];
    private string directory = "";
    /// <inheritdoc/>
    public IReadOnlyList<SceneTool> Tools => [new("lab_ping", "核实工作进程", JsonSerializer.SerializeToElement(new { type = "object" }))];
    /// <inheritdoc/>
    public event Action? OutboxChanged;
    /// <inheritdoc/>
    public void Initialize(string root)
    {
        directory = root;
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "extension.json")));
        if (doc.RootElement.GetProperty("version").GetString() != "3.0.0") return;
        File.WriteAllText(Path.Combine(root, "session.db"), "unfinished migration");
        throw new InvalidOperationException("模拟初始化失败");
    }
    /// <inheritdoc/>
    public object Invoke(SceneContext context, string action, JsonElement input)
    {
        switch (action)
        {
            case "lab_ping":
                Console.WriteLine("插件控制台不承担消息传输。");
                return new { pid = Environment.ProcessId, context.Actor, context.IsCreator, input };
            case "context":
                context.MarkStateChanged();
                return new { agent = context.Agents.Single().Key, member = context.GetMembers().Single().DisplayName,
                    message = context.ReadPublicMessage(input.GetGuid())?.Content };
            case "intent": return new SceneTransferIntent("POST", "echo", new Dictionary<string, string> { ["key"] = "demo" });
            case "exit":
                if (Environment.GetCommandLineArgs().Contains("--scene-worker")) Environment.Exit(12);
                break;
        }
        return new { ready = true };
    }

    /// <inheritdoc/>
    public void Notify(SceneNotice notice)
    {
        if (notice.Kind != "probe") return;
        deliveries.Add(new(Guid.NewGuid(), notice.Room, notice.Generation, notice.Member!.Value, 1,
            SceneDeliveryPurpose.Notification, "收到"));
        web.Add(new(Guid.NewGuid(), notice.Room, notice.Generation, null, "ready", JsonSerializer.SerializeToElement(new { })));
        OutboxChanged?.Invoke();
    }
    /// <inheritdoc/>
    public void ValidateChatSend(SceneContext context, Guid? privateRecipient)
    {
        if (privateRecipient.HasValue) throw new ArgumentException("仅限公屏");
    }
    /// <inheritdoc/>
    public IReadOnlyList<ChatDeliveryTarget> RouteChat(SceneContext context, ChatRoutingMessage message) =>
        [new(context.Actor, SceneDeliveryPurpose.Notification) { Guide = message.Content }];
    /// <inheritdoc/>
    public (bool Free, string Notice) ChangeMode(SceneContext context, string? mode) => (mode == "free", "已切换");
    /// <inheritdoc/>
    public string ReplyGuide(Guid task, bool optional) => task.ToString("N");
    /// <inheritdoc/>
    public IReadOnlyList<SceneDelivery> Pending() => deliveries;
    /// <inheritdoc/>
    public IReadOnlyList<SceneWebEvent> PendingWebEvents() => web;
    /// <inheritdoc/>
    public void Acknowledge(Guid eventId)
    {
        deliveries.RemoveAll(e => e.Id == eventId);
        web.RemoveAll(e => e.Id == eventId);
    }
    /// <inheritdoc/>
    public async Task<SceneBinaryResult> TransferAsync(SceneContext context, string operation, SceneBinaryRequest request,
        Func<Action, Task> commit, CancellationToken cancellationToken)
    {
        if (operation == "await-cancellation")
        {
            OutboxChanged?.Invoke();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }
        var body = new MemoryStream();
        await request.Body.CopyToAsync(body, cancellationToken);
        await commit(() =>
        {
            if (operation == "fail") throw new ArgumentException("提交失败");
            File.WriteAllText(Path.Combine(directory, "written"), context.GetMembers().Single().DisplayName);
        });
        body.Position = 0;
        return new(200, body, request.ContentType!, "echo.bin");
    }
    /// <inheritdoc/>
    public void Dispose() { }
}
