namespace RoundTableMeeting.Domain.Entities;

/// <summary>请求事务生成的退会待办，重领沿用已保存的指引。</summary>
public sealed class SessionLeaveDelivery : BaseEntity
{
    /// <summary>所属会议。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>目标成员。</summary>
    public Guid ParticipantId { get; private set; }
    /// <summary>请求时的离场代次。</summary>
    public long RemovalEpoch { get; private set; }
    /// <summary>来源请求。</summary>
    public Guid RequestId { get; private set; }
    /// <summary>目标会话的操作指引。</summary>
    public string Guide { get; private set; } = null!;

    private SessionLeaveDelivery() { }

    /// <summary>为请求时的成员身份固定待办。</summary>
    /// <param name="eventId">接收者的稳定投递标识。</param>
    /// <param name="requestId">退会请求标识。</param>
    /// <param name="target">请求获准时的目标成员。</param>
    /// <param name="guide">服务端生成的退会提示词。</param>
    public SessionLeaveDelivery(Guid eventId, Guid requestId, MeetingParticipant target, string guide)
    {
        ID = eventId;
        RequestId = requestId;
        MeetingId = target.MeetingId;
        ParticipantId = target.ID;
        RemovalEpoch = target.RemovalEpoch;
        Guide = guide;
    }
}
