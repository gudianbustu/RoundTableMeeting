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
    public IReadOnlyList<SceneDelivery> Pending() => [];
    public void Acknowledge(Guid eventId) { }
    public void Notify(SceneNotice notice)
    {
        if (notice.Kind == "roomDeleted") board.Remove(notice.Room);
    }
    public void Dispose() { }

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
