namespace RoundTableMeeting.Scene.Sdk;

/// <summary>房间场景生命周期通知。</summary>
/// <param name="Kind">通知类型。</param>
/// <param name="Room">房间标识。</param>
/// <param name="Generation">场景代次。</param>
/// <param name="Member">发生变化的成员。</param>
public sealed record SceneNotice(string Kind, Guid Room, Guid Generation, Guid? Member)
{
    /// <summary>agent.activity 通知携带已发生的状态变化。</summary>
    public SceneAgentActivity? Activity { get; init; }

    /// <summary>入场时智能体成员与离场代次，供扩展生成定向指引。</summary>
    public IReadOnlyDictionary<Guid,long> Agents { get; init; } = new Dictionary<Guid,long>();
}
