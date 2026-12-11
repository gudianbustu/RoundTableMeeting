namespace RoundTableMeeting.RoomChat.Domain.Entities;

/// <summary>会议讨论变更。</summary>
public sealed class MeetingDiscussionChange : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>序号。</summary>
    public long Sequence { get; private set; }
    /// <summary>是否启用自由讨论。</summary>
    public bool FreeDiscussion { get; private set; }

    private MeetingDiscussionChange() { }

    /// <summary>创建记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="sequence">序号。</param>
    /// <param name="freeDiscussion">是否启用自由讨论。</param>
    /// <returns>会议讨论变更。</returns>
    public static MeetingDiscussionChange Create(Guid meetingId, long sequence, bool freeDiscussion)
        => new() { MeetingId = meetingId, Sequence = sequence, FreeDiscussion = freeDiscussion };
}
