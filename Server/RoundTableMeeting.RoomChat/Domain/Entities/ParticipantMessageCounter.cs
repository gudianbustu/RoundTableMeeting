namespace RoundTableMeeting.RoomChat.Domain.Entities;

/// <summary>参与者自己的可见序号；不会因第三人的私聊递增。</summary>
public sealed class ParticipantMessageCounter : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; set; }
    /// <summary>参会者标识。</summary>
    public Guid ParticipantId { get; set; }
    /// <summary>已分配的最大可见序号。</summary>
    public long HighWatermark { get; set; }
}
