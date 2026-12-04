namespace RoundTableMeeting.Domain.Entities;

/// <summary>与消息在同一事务创建的会话待办，ID 即稳定的出站事件标识。</summary>
public sealed class SessionInboxEntry : BaseEntity
{
    /// <summary>所属会议。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>收件会话的参会身份。</summary>
    public Guid ParticipantId { get; private set; }
    /// <summary>写入时的离场代次，退出重入后不再领取本代次的待办。</summary>
    public long RemovalEpoch { get; private set; }
    /// <summary>持久化正文及附件的消息标识。</summary>
    public Guid MessageId { get; private set; }
    /// <summary>发送时确认的会话动作性质。</summary>
    public string Purpose { get; private set; } = null!;
    /// <summary>生成待办时确定的可信会话指引。</summary>
    public string Guide { get; private set; } = null!;
    /// <summary>业务动作已完成或待办已撤销。</summary>
    public bool Completed { get; private set; }

    /// <summary>讨论切回点名后，此可选接话已失效，游标读取也跳过该项。</summary>
    public bool Withdrawn { get; private set; }

    private SessionInboxEntry() { }

    /// <summary>为当前成员代次登记一份待投递消息指引。</summary>
    /// <param name="eventId">按消息、身份和输出类型派生的事件标识。</param>
    /// <param name="message">已通过校验的消息。</param>
    /// <param name="recipient">发送时具有接收资格的会话。</param>
    /// <param name="purpose">指引的动作性质。</param>
    /// <param name="guide">服务端生成的可信提示词。</param>
    public SessionInboxEntry(Guid eventId, MeetingMessage message, MeetingParticipant recipient, string purpose, string guide)
    {
        ID = eventId;
        MeetingId = message.MeetingId;
        ParticipantId = recipient.ID;
        RemovalEpoch = recipient.RemovalEpoch;
        MessageId = message.ID;
        Purpose = purpose;
        Guide = guide;
    }
}
