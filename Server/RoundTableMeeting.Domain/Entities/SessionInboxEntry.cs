namespace RoundTableMeeting.Domain.Entities;

/// <summary>收件会话的待办，ID 即稳定的出站事件标识。</summary>
public sealed class SessionInboxEntry : BaseEntity
{
    /// <summary>所属会议。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>收件会话的参会身份。</summary>
    public Guid ParticipantId { get; private set; }
    /// <summary>写入时的离场代次，退出重入后不再领取本代次的待办。</summary>
    public long RemovalEpoch { get; private set; }
    /// <summary>发送时确认的会话动作性质。</summary>
    public string Purpose { get; private set; } = null!;
    /// <summary>生成待办时确定的可信会话指引。</summary>
    public string Guide { get; private set; } = null!;
    /// <summary>业务动作已完成或待办已撤销。</summary>
    public bool Completed { get; private set; }

    /// <summary>待办已撤销，游标读取时跳过该项。</summary>
    public bool Withdrawn { get; private set; }

    /// <summary>事件发生时的场景数据。</summary>
    public string? SceneDataJson { get; init; }

    /// <summary>产生该待办的场景代次。</summary>
    public Guid? SceneGeneration { get; init; }

    /// <summary>可见成员的 JSON 数组。星号表示房间公开，空值仅收件人可见。</summary>
    public string? ActivityRecipients { get; init; }

    /// <summary>Agent 已通过 next 领取此待办。</summary>
    public bool Claimed { get; private set; }

    private SessionInboxEntry() { }

    /// <summary>为当前成员代次登记一份待投递指引。</summary>
    /// <param name="eventId">稳定的出站事件标识。</param>
    /// <param name="recipient">发送时具有接收资格的会话。</param>
    /// <param name="purpose">指引的动作性质。</param>
    /// <param name="guide">服务端生成的可信提示词。</param>
    public SessionInboxEntry(Guid eventId, MeetingParticipant recipient, string purpose, string guide)
    {
        ID = eventId;
        MeetingId = recipient.MeetingId;
        ParticipantId = recipient.ID;
        RemovalEpoch = recipient.RemovalEpoch;
        Purpose = purpose;
        Guide = guide;
    }
}
