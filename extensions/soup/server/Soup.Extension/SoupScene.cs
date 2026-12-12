using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RoundTableMeeting.Scene.Sdk;

namespace Soup.Extension;

public sealed class SoupScene : ISceneExtension, ISceneOutboxNotifications, ISceneChatDeliveryRule, ISceneChatSendRule
{
    private SoupStore store = null!;
    public event Action? OutboxChanged;
    public void Initialize(string root) => store = new SoupStore(root);
    public void Dispose() { }
    public IReadOnlyList<SceneDelivery> Pending() => store.Pending();
    public void Acknowledge(Guid eventId) => store.Remove(eventId);

    private static SceneTool Tool(string name, string description, params string[] fields)
    {
        var properties = new Dictionary<string, object>();
        var required = new List<string>();
        if (name != "state") fields = ["roundId","operationId",..fields];
        foreach (var field in fields)
        {
            string key = field.TrimEnd('?');
            if (field == key) required.Add(key);
            properties[key] = key switch
            {
                "question" or "guess" => new { type = "integer", minimum = 1 },
                "roundId" or "operationId" or "turnId" => new { type = "string", format = "uuid" },
                "answer" => new { type = "string", @enum = new[] { "是","否","无关","改问" } },
                "verdict" => new { type = "string", @enum = new[] { "成立","继续推理" } },
                _ => new { type = "string" }
            };
        }
        return new("soup_" + name, description, JsonSerializer.SerializeToElement(
            new { type = "object", properties, required, additionalProperties = false }));
    }

    public IReadOnlyList<SceneTool> Tools { get; } =
    [
        Tool("state","读取本人视图。actions 是可用动作后缀。写入携带 roundId、新 UUID operationId，轮次动作带 turnId。"),
        Tool("host","担任主持人，需私下准备题目。"),
        Tool("join","候场时加入推理。"),
        Tool("leave","退出候场席位。"),
        Tool("prepare","私下保存标题、汤面和汤底。","title","story","truth"),
        Tool("start","题目和玩家就绪后开局。","turnId"),
        Tool("ask","提出可用是否回答的问题。","turnId","text"),
        Tool("pass","跳过当前轮次。","turnId"),
        Tool("solve","提交完整推理。","turnId","text"),
        Tool("answer","裁定当前问题，改问时必须给出 reason。","turnId","answer","reason?"),
        Tool("judge","判定当前推理，继续推理时必须给出 feedback。","turnId","verdict","feedback?"),
        Tool("guess","在共享线索板添加待验证猜想。","text"),
        Tool("pin","选取是或否的题号上板，可关联猜想序号，均从 1 起。","question","guess?"),
        Tool("reveal","主动结束并公开汤底。","turnId"),
        Tool("reset","返回候场开启新局。")
    ];

    public object Invoke(SceneContext context, string action, JsonElement input)
    {
        var actor = context.Actor;
        if (action == "soup_state")
            return store.Change(context.Room, context.Generation, g => g, read:true).View(actor);
        if (input.ValueKind != JsonValueKind.Object || !Tools.Any(t => t.Name == action))
            throw new ArgumentException("无效的海龟汤动作。");
        var request = Fields.Id(input, "operationId");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(action + input.GetRawText())));
        var result = store.Change(context.Room, context.Generation, game =>
        {
            if (Fields.Id(input, "roundId") != game.Id) throw new ArgumentException("本局已结束，请刷新。");
            game.Agents = new(context.Agents);
            return game.Apply(actor, action[5..], input);
        }, actor, request, hash);
        context.MarkStateChanged();
        OutboxChanged?.Invoke();
        return result.View(actor);
    }

    public void Notify(SceneNotice notice)
    {
        if (notice.Kind == "roomDeleted") { store.Remove(notice.Room, true); return; }
        if (notice.Kind is not ("enter" or "memberJoined" or "memberLeft")) return;
        store.Change(notice.Room, notice.Generation, game =>
        {
            var responsible = game.Responsible;
            if (notice.Kind == "memberLeft" && notice.Member is Guid actor)
            {
                game.Agents.Remove(actor);
                game.Depart(actor);
            }
            else
            {
                foreach (var (id, epoch) in notice.Agents) game.Agents[id] = epoch;
                if (notice.Member is Guid member) game.Return(member);
            }
            if (responsible != game.Responsible) game.Turn = Guid.NewGuid();
            return game;
        });
        OutboxChanged?.Invoke();
    }

    public void ValidateChatSend(SceneContext context, Guid? privateRecipient)
    {
        if (privateRecipient.HasValue) throw new ArgumentException("海龟汤场景仅支持公屏讨论。");
    }

    public IReadOnlyList<ChatDeliveryTarget> RouteChat(SceneContext context, ChatRoutingMessage message) =>
        message.PrivateRecipient.HasValue ? [] : message.Mentions.Distinct()
            .Where(id => id != context.Actor && context.Agents.ContainsKey(id))
            .Select(id => new ChatDeliveryTarget(id, SceneDeliveryPurpose.Notification, false)
            { Guide = "公屏点名。用 soup_state 核对可用动作。受邀时可加入或主持，聊天请勿泄露汤底。" }).ToArray();
}
