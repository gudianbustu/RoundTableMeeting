namespace RoundTableMeeting.RoomChat.Domain.Entities;

/// <summary>只在获准参与者范围内连续编号的消息投影。</summary>
public sealed class ParticipantMessageView : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; set; }
    /// <summary>参会者标识。</summary>
    public Guid ParticipantId { get; set; }
    /// <summary>消息标识。</summary>
    public Guid MessageId { get; set; }
    /// <summary>序号。</summary>
    public long Sequence { get; set; }
}
