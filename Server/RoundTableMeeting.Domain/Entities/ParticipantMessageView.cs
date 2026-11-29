namespace RoundTableMeeting.Domain.Entities;

/// <summary>只在获准参与者范围内连续编号的消息投影。</summary>
public sealed class ParticipantMessageView : BaseEntity
{
    public Guid MeetingId { get; set; }
    public Guid ParticipantId { get; set; }
    public Guid MessageId { get; set; }
    public long Sequence { get; set; }
}
