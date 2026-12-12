using RoundTableMeeting.Scene.Sdk;
using System.Text.Json;

namespace Meeting.Scene.Extension;

/// <summary>默认会议使用房间聊天，按讨论模式安排 Agent 回复。</summary>
public sealed class DefaultMeeting : ISceneExtension, ISceneMeetingDiscussion
{
    private BoardStore board = null!;
    public IReadOnlyList<SceneTool> Tools => BoardRequest.Tools;
    public void Initialize(string root) => board = new BoardStore(root);
    public object Invoke(SceneContext context, string action, JsonElement input) => board.Invoke(context, action, input);
    public void Notify(SceneNotice notice)
    {
        if (notice.Kind == "roomDeleted") board.Remove(notice.Room);
    }
    public void Dispose() { }

    public (bool Free, string Notice) ChangeMode(SceneContext context, string? mode)
    {
        if (!context.IsCreator) throw new ArgumentException("只有房主可以切换讨论模式。");
        return mode switch
        {
            "free" => (true, "已切换为自由讨论。"),
            "directed" => (false, "已切换为点名讨论。"),
            _ => throw new ArgumentException("未知讨论模式。")
        };
    }

    public string ReplyGuide(Guid task, bool optional) =>
        $"可调用 reply 回复，taskId={task:D}。" + (optional ? "也可调用 skip 跳过。" : "");

    public IReadOnlyList<ChatDeliveryTarget> RouteChat(SceneContext context, ChatRoutingMessage message)
    {
        if (message.PrivateRecipient is Guid peer)
            return [new(peer, SceneDeliveryPurpose.ActionRequired)];
        bool open = message.FreeDiscussion && message.Mentions.Count == 0 && !message.GroupMention;
        IEnumerable<Guid> recipients = open ? context.Agents.Keys : message.Mentions;
        return recipients.Where(id => id != context.Actor && context.Agents.ContainsKey(id))
            .Distinct().Select(id => new ChatDeliveryTarget(id, SceneDeliveryPurpose.ActionRequired,
                message.FreeDiscussion && (open || message.GroupMention))).ToArray();
    }
}
