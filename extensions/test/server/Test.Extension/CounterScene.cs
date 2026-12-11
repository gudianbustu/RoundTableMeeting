using Test.Application;
using Test.Repository.Sqlite;
using RoundTableMeeting.Scene.Sdk;
using System.Text.Json;

namespace Test.Extension;

public sealed class CounterScene : ISceneExtension, ISceneWebEventSource, ISceneOutboxNotifications
{
    /// <inheritdoc/>
    public event Action? OutboxChanged;

    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, SceneWebEvent> reminders = new();
    private CounterStore store = null!;
    public IReadOnlyList<SceneTool> Tools { get; } = [new("test_read","读取当前房间的计数",JsonSerializer.SerializeToElement(new { type="object", properties=new {}, additionalProperties=false })),
        new("test_apply","执行发给你的加值任务", JsonSerializer.SerializeToElement(new {
            type="object", properties=new { taskId=new { type="string", format="uuid" } }, required=new[]{"taskId"}, additionalProperties=false }))];
    public void Initialize(string root) => store = new CounterStore(root);
    public object Invoke(SceneContext context, string action, JsonElement input)
    {
        if (action == "remind")
        {
            var eventId = Guid.NewGuid();
            reminders[eventId] = SceneReminder.Create(eventId, context.Room, context.Generation, [context.Actor], "test.reminder", JsonSerializer.SerializeToElement(new { }));
            OutboxChanged?.Invoke();
            return new { eventId };
        }
        if (action == "test_read") return new { value=store.Read(context.Room) };
        if (action == "test_apply")
        {
            if (!context.Agents.TryGetValue(context.Actor,out var epoch)) throw new ArgumentException("需要收件 Agent 执行。");
            store.Apply(ReadId(input,"taskId"),context.Room,context.Generation,context.Actor,epoch);
            context.MarkStateChanged();
            OutboxChanged?.Invoke();
            return new { value=store.Read(context.Room) };
        }
        if (action is "add" or "assign")
        {
            var operationId = ReadId(input,"operationId");
            if (!input.TryGetProperty("amount",out var value) || value.ValueKind != JsonValueKind.Number ||
                !value.TryGetInt32(out var amount) || amount <= 0) throw new ArgumentException("请输入正整数。");
            var member = action == "assign" ? ReadId(input,"recipient") : Guid.Empty;
            long epoch = 0;
            if (action == "assign" && !context.Agents.TryGetValue(member,out epoch)) throw new ArgumentException("请选择在会 Agent。");
            store.AddOrAssign(operationId,context.Room,context.Generation,context.Actor,member,epoch,amount);
            context.MarkStateChanged();
            OutboxChanged?.Invoke();
            return new { value=store.Read(context.Room) };
        }
        if (action != "increment" || input.ValueKind != JsonValueKind.Object ||
            !input.TryGetProperty("operationId", out var operation) || operation.ValueKind != JsonValueKind.String || !operation.TryGetGuid(out var id) ||
            !input.TryGetProperty("recipient", out var target) || target.ValueKind != JsonValueKind.String || !target.TryGetGuid(out var recipient))
            throw new ArgumentException("计数器动作或参数无效。");
        var valueAfter = new CounterActions(store).Increment(id,context.Room,context.Generation,context.Actor,recipient,context.Agents);
        context.MarkStateChanged();
        OutboxChanged?.Invoke();
        return new { value=valueAfter };
    }
    private static Guid ReadId(JsonElement input, string key)
    {
        if (input.ValueKind == JsonValueKind.Object && input.TryGetProperty(key,out var field) &&
            field.ValueKind == JsonValueKind.String && field.TryGetGuid(out var id) && id != Guid.Empty) return id;
        throw new ArgumentException("缺少有效标识：" + key);
    }

    public void Notify(SceneNotice notice)
    {
        if (notice.Kind is "enter" or "memberJoined") { store.Welcome(notice.Room,notice.Generation,notice.Agents); OutboxChanged?.Invoke(); }
        if (notice.Kind == "roomDeleted") store.Delete(notice.Room);
    }
    public IReadOnlyList<SceneDelivery> Pending() => store.Pending().Select(e =>
        new SceneDelivery(e.Id,e.Room,e.Generation,e.Recipient,e.Epoch,SceneDeliveryPurpose.Notification,$"本房间计数已增加到 {e.Value}。"))
        .Concat(store.Assignments().Select(e => new SceneDelivery(e.Id,e.Room,e.Generation,e.Recipient,e.Epoch,SceneDeliveryPurpose.ActionRequired,
            $"请为本房间计数器增加 {e.Amount}，通过 scene_tools 查询当前代次，再用 scene_call 执行 test_apply，input 中的 taskId 为 {e.Id:D}。")))
        .Concat(store.Instructions().Select(e => new SceneDelivery(e.Id,e.Room,e.Generation,e.Recipient,e.Epoch,SceneDeliveryPurpose.Notification,
            "欢迎进入测试插件的计数器用例。你是本房间的计数参与者。本场景的操作有 test_read（按需读取计数）和 test_apply（执行指派给你的加值任务）。读完本通知后继续等待。收到加值任务时，通过 scene_tools 查询代次，再用 scene_call 执行 test_apply，input 中传入任务的 taskId。"))).ToArray();
    public IReadOnlyList<SceneWebEvent> PendingWebEvents() => reminders.Values.ToArray();
    public void Acknowledge(Guid eventId)
    {
        if (!reminders.TryRemove(eventId, out _)) store.Confirm(eventId);
    }
    public void Dispose() { }
}
