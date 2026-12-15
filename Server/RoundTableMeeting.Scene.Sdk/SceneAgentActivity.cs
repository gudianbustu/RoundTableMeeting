namespace RoundTableMeeting.Scene.Sdk;

/// <summary>单个待办或 Agent 连接的状态变化。版本按成员、待办分别比较。</summary>
/// <param name="Member">Agent 成员。</param>
/// <param name="EventId">待办标识；连接变化为空。</param>
/// <param name="State">pending、processing、working、completed 或连接状态。</param>
/// <param name="Version">当前状态版本。</param>
/// <param name="Recipients">公开活动为空，定向活动限定成员。</param>
public sealed record SceneAgentActivity(Guid Member, Guid? EventId, string State, long Version, IReadOnlyList<Guid>? Recipients)
{
    /// <summary>活动标识，连接基态为空。</summary>
    public Guid? ActivityId { get; init; } = EventId;
    /// <summary>对应的场景代次。</summary>
    public Guid Generation { get; init; }
    /// <summary>活动的可见范围。</summary>
    public string Scope => Recipients == null ? "public" : "private";
    /// <summary>当前阶段简述。</summary>
    public string? Text { get; init; }
    /// <summary>展示失效时间，与连接续租无关。</summary>
    public DateTimeOffset? ExpiresAt { get; init; }
    /// <summary>真实附件传输优先于一般工作。</summary>
    public bool Transfer { get; init; }
}
