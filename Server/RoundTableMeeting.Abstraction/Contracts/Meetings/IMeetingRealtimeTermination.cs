using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>在成员移除或会议删除时结束相应实时连接并通知订阅者。</summary>
public interface IMeetingRealtimeTermination
{
    /// <summary>删除完成后释放本场传输连接及临时状态。</summary>
    /// <param name="meetingId">会议标识。</param>
    void TerminateMeeting(Guid meetingId);
    /// <summary>终止指定参会者在该会议中的实时通信。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <param name="factId">已提交的本次离场事实标识，重投时保持一致。</param>
    Task TerminateParticipantAsync(Guid meetingId, Guid participantId, Guid factId, CancellationToken cancellationToken = default);
}
