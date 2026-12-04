namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>创建者已撤销成员资格，可立即关闭其原有绑定。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="FactId">该成员代次被移除的稳定事实标识。</param>
/// <param name="ParticipantId">被移除的身份。</param>
public sealed record ParticipantRemoved(Guid MeetingId, Guid FactId, Guid ParticipantId) : MeetingEvent(MeetingId)
{
    /// <summary>按成员代次关联首次移除、重复请求和旧页面终止。</summary>
    /// <param name="meetingId">所属会议。</param>
    /// <param name="participantId">被移除身份。</param>
    /// <param name="revision">本次移除的成员修订号。</param>
    /// <returns>稳定的移除事实标识。</returns>
    public static Guid FactIdFor(Guid meetingId, Guid participantId, long revision)
        => MeetingDeliveryId.Create(meetingId, participantId, participantId, FormattableString.Invariant($"ParticipantRemoved/{revision}"));
}
