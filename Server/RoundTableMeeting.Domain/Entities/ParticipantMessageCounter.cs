namespace RoundTableMeeting.Domain.Entities;

/// <summary>参与者自己的可见序号；不会因第三人的私聊递增。</summary>
public sealed class ParticipantMessageCounter : BaseEntity
{
    public Guid MeetingId { get; set; }
    public Guid ParticipantId { get; set; }
    public long HighWatermark { get; set; }
}
