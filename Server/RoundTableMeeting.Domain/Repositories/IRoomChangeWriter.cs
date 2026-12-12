using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Domain.Repositories;

/// <summary>在房间业务事务内登记需要可靠交接的变更。</summary>
public interface IRoomChangeWriter
{
    /// <summary>登记成员正式入场或离场，绑定当时的场景。</summary>
    /// <param name="member">已更新的成员。</param>
    /// <param name="ct">业务事务取消令牌。</param>
    Task MembershipAsync(MeetingParticipant member, CancellationToken ct);

    /// <summary>登记房间删除后的业务清理。</summary>
    /// <param name="room">待删除的房间。</param>
    void Deleted(Guid room);
}
