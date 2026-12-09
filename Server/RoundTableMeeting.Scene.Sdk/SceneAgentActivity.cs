namespace RoundTableMeeting.Scene.Sdk;

/// <summary>单个待办或 Agent 连接的状态变化。版本按成员、待办分别比较。</summary>
/// <param name="Member">Agent 成员。</param>
/// <param name="EventId">待办标识；连接变化为空。</param>
/// <param name="State">pending、processing、completed 或连接状态。</param>
/// <param name="Version">当前状态版本。</param>
/// <param name="Recipients">公开活动为空，定向活动限定成员。</param>
public sealed record SceneAgentActivity(Guid Member, Guid? EventId, string State, long Version, IReadOnlyList<Guid>? Recipients);
