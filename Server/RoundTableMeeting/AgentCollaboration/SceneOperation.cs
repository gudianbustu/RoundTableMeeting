using System.Text.Json;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>通过已绑定的对端房间执行场景操作。</summary>
/// <param name="SceneGeneration">查询所得代次。</param>
/// <param name="Name">操作名称。</param>
/// <param name="Input">业务参数。</param>
public sealed record SceneOperation(Guid SceneGeneration, string Name, JsonElement Input);
