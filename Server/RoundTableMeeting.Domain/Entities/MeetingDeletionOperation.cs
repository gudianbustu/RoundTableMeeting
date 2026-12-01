namespace RoundTableMeeting.Domain.Entities;

// This receipt has no foreign key to deleted business data and contains no meeting content.
/// <summary>会议删除操作。</summary>
public sealed class MeetingDeletionOperation : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>用于识别重复操作的标识。</summary>
    public Guid OperationId { get; private set; }
    /// <summary>创建者用户标识。</summary>
    public Guid CreatorUserId { get; private set; }
    /// <summary>操作已完成。</summary>
    public bool Completed { get; private set; }
    /// <summary>完成时间（UTC）。</summary>
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    /// <summary>初始化会议删除操作。</summary>
    public MeetingDeletionOperation() { }
    /// <summary>创建记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="creatorUserId">创建者用户标识。</param>
    /// <param name="operationId">用于识别重复操作的标识。</param>
    /// <returns>会议删除操作。</returns>
    public static MeetingDeletionOperation Create(Guid meetingId, Guid creatorUserId, Guid? operationId = null)
    {
        if (meetingId == Guid.Empty || creatorUserId == Guid.Empty || operationId == Guid.Empty)
            throw new ArgumentException("Deletion identity is required.");
        return new() { OperationId = operationId ?? Guid.NewGuid(), MeetingId = meetingId, CreatorUserId = creatorUserId };
    }
    /// <summary>将投递标记为完成。</summary>
    /// <param name="now">本次操作使用的时间。</param>
    public void Complete(DateTimeOffset now) { Completed = true; CompletedAtUtc ??= now; }
}
