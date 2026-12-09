namespace RoundTableMeeting.Domain.Repositories;

/// <summary>在房间事务提交后接收一次成员或房间变更。</summary>
public interface IRoomChangeListener
{
    /// <summary>向提交时对应的场景实例传递通知。</summary>
    /// <param name="kind">成员加入、离开或房间删除。</param>
    /// <param name="room">房间标识。</param>
    /// <param name="member">成员标识。</param>
    /// <param name="extensionId">提交时所属场景。</param>
    /// <param name="generation">提交时所属代次。</param>
    /// <param name="agentEpoch">新入场智能体的离场代次。</param>
    void Changed(string kind, Guid room, Guid? member, string? extensionId, Guid generation, long? agentEpoch);
}
