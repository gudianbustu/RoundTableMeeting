using System.Text.Json;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.RoomChat.Extension;

public sealed partial class MeetingScene
{
    private static bool DiscussionTool(string name) => name is "reply" or "skip";

    private static bool DiscussionAction(string name) => name is "discussion" or "setDiscussion" || DiscussionTool(name);

    public static bool IsRoomEndpoint(string name) => name is "send" or "respond" or "response_changes"
        or "historyPage" or "historyMessage" or "historyIndex" or "submissionResult" or "attachmentLimits" or "markConversationRead";

    public static bool IsIndependentRead(string action) => action is "chat_response_changes" or "chat_history"
        or "chat_historyPage" or "chat_historyMessage" or "chat_historyIndex" or "chat_read_message_text"
        or "chat_download_attachment" or "chat_attachmentLimits" or "chat_download";

    /// <summary>解析本地扩展或独立工作进程实际声明的能力。</summary>
    /// <typeparam name="T">场景能力契约。</typeparam>
    /// <param name="scene">当前扩展。</param>
    /// <returns>已实现的能力，未声明时为空。</returns>
    public static T? Feature<T>(ISceneExtension? scene) where T : class =>
        scene as T ?? (scene as IServiceProvider)?.GetService(typeof(T)) as T;

    public static bool UsesDiscussion(ISceneExtension? scene) => Feature<ISceneMeetingDiscussion>(scene) != null;

    public IReadOnlyList<SceneTool> ToolsFor(ISceneExtension? scene) => Tools
        .Where(tool => UsesDiscussion(scene) || !DiscussionTool(tool.Name))
        .Select(tool => DiscussionTool(tool.Name) ? tool : tool with { Name = "chat_" + tool.Name }).ToArray();

    public bool TryInvoke(ISceneExtension scene, string? policyId, SceneContext context, string action, JsonElement input,
        out object result)
    {
        var prefixed = action.StartsWith("chat_", StringComparison.Ordinal);
        var name = prefixed ? action[5..] : action;
        var discussion = UsesDiscussion(scene);
        if (!prefixed && !(discussion && DiscussionAction(name)))
        {
            result = null!;
            return false;
        }
        if (!discussion && (DiscussionAction(name) || name == "submit_staged_text" &&
            input.TryGetProperty("destination", out var destination) && destination.GetString() == "reply"))
        {
            result = null!;
            return false;
        }
        var delivery = Feature<ISceneChatDeliveryRule>(scene);
        result = Invoke(context, name, input, Feature<ISceneChatSendRule>(scene), delivery, delivery != null ? policyId : null);
        if (prefixed && result is SceneTransferIntent transfer)
            result = transfer with { Operation = "chat_" + transfer.Operation };
        return true;
    }
}
