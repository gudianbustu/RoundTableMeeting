using RoundTableMeeting.Scene.Sdk;
using System.Text.Json;

namespace Meeting.Scene.Extension;

/// <summary>默认会议使用房间聊天，按讨论模式安排 Agent 回复。</summary>
public sealed class DefaultMeeting : ISceneExtension, ISceneMeetingDiscussion
{
    public IReadOnlyList<SceneTool> Tools => [];
    public void Initialize(string root) { }
    public object Invoke(SceneContext context, string action, JsonElement input) => throw new ArgumentException("未知会议操作。");
    public IReadOnlyList<SceneDelivery> Pending() => [];
    public void Acknowledge(Guid eventId) { }
    public void Notify(SceneNotice notice) { }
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
