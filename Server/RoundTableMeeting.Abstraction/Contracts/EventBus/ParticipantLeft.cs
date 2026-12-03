namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>离会事务已经提交的业务事实。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="FactId">已提交的成员离场事实标识。</param>
/// <param name="ParticipantId">发生变化的参会者。</param>
public sealed record ParticipantLeft(Guid MeetingId, Guid FactId, Guid ParticipantId) : MeetingEvent(MeetingId)
{
    /// <summary>同一成员代次只有一次离场事实；多个幂等请求可指向同一事实。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">离场参会者标识。</param>
    /// <param name="membershipRevision">持久化回执的成员关系修订号。</param>
    /// <returns>同一事实在不同请求和服务重启后保持一致的标识。</returns>
    public static Guid FactIdFor(Guid meetingId, Guid participantId, long membershipRevision)
        => MeetingDeliveryId.Create(meetingId, participantId, participantId, FormattableString.Invariant($"ParticipantLeft/{membershipRevision}"));
}
