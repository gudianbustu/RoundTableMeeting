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

    public static bool UsesDiscussion(ISceneExtension? scene) => scene is ISceneMeetingDiscussion;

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
        result = Invoke(context, name, input, scene as ISceneChatSendRule, scene as ISceneChatDeliveryRule,
            scene is ISceneChatDeliveryRule ? policyId : null);
        if (prefixed && result is SceneTransferIntent transfer)
            result = transfer with { Operation = "chat_" + transfer.Operation };
        return true;
    }
}
