namespace RoundTableMeeting.Scene.Sdk;

/// <summary>经宿主授权的动作上下文。</summary>
/// <param name="Room">房间标识。</param>
/// <param name="Generation">场景代次。</param>
/// <param name="Actor">操作成员。</param>
/// <param name="Agents">当前可接收事件的智能体及离场代次。</param>
public sealed record SceneContext(Guid Room, Guid Generation, Guid Actor, IReadOnlyDictionary<Guid, long> Agents);
