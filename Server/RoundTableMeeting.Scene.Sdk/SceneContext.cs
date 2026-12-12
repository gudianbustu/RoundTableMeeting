namespace RoundTableMeeting.Scene.Sdk;

/// <summary>经宿主授权的动作上下文。</summary>
/// <param name="Room">房间标识。</param>
/// <param name="Generation">场景代次。</param>
/// <param name="Actor">操作成员。</param>
/// <param name="GetAgents">当前可接收事件的智能体及离场代次。</param>
/// <param name="IsCreator">当前操作者是否为房间创建者，由宿主核实。</param>
public sealed record SceneContext(Guid Room, Guid Generation, Guid Actor, Func<IReadOnlyDictionary<Guid, long>> GetAgents, bool IsCreator)
{
    /// <summary>当前动作内按需取得的智能体收件名单。</summary>
    public IReadOnlyDictionary<Guid, long> Agents => GetAgents();

    /// <summary>本次动作是否已写入需要页面重新读取的状态。</summary>
    public bool StateChanged { get; private set; }

    /// <summary>扩展在成功写入后调用，由宿主通知页面。</summary>
    public void MarkStateChanged() => StateChanged = true;

    /// <summary>在当前同步动作内按需读取本场成员资料，包含已离场成员。</summary>
    public required Func<IReadOnlyList<SceneMember>> GetMembers { get; init; }

    /// <summary>在本次场景动作中按标识读取本房间公屏文字，私聊及其他房间消息不可见。</summary>
    public Func<Guid, ScenePublicMessage?> ReadPublicMessage { get; init; } = null!;
}
