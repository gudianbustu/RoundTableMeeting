namespace RoundTableMeeting.Domain.Entities;

/// <summary>识别重复创建会议请求的回执。</summary>
public sealed class MeetingCreationReceipt : BaseEntity
{
    /// <summary>创建者用户标识。</summary>
    public Guid CreatorUserId { get; private set; }
    /// <summary>发起创建操作时使用的幂等请求标识。</summary>
    public Guid CreationRequestId { get; private set; }
    /// <summary>会议标识。</summary>
    public Guid? MeetingId { get; private set; }
    /// <summary>首次创建时选定的场景，用于核对重复请求。</summary>
    public string? InitialSceneId { get; private set; }
    /// <summary>状态。</summary>
    public MeetingCreationReceiptState State { get; private set; }
    /// <summary>创建时间（UTC）。</summary>
    public DateTimeOffset CreatedAtUtc { get; private set; }
    /// <summary>到期时间（UTC）。</summary>
    public DateTimeOffset? ExpiresAtUtc { get; private set; }
    /// <summary>初始化识别重复创建会议请求的回执。</summary>
    public MeetingCreationReceipt() { }
    private MeetingCreationReceipt(Guid creatorUserId, Guid requestId, Guid meetingId, DateTimeOffset createdAtUtc)
    {
        if (creatorUserId == Guid.Empty || requestId == Guid.Empty || meetingId == Guid.Empty) throw new ArgumentException("Receipt identifiers are required.");
        CreatorUserId = creatorUserId; CreationRequestId = requestId; MeetingId = meetingId; State = MeetingCreationReceiptState.Active; CreatedAtUtc = createdAtUtc;
    }
    /// <summary>创建记录。</summary>
    /// <param name="creatorUserId">创建者用户标识。</param>
    /// <param name="requestId">请求标识。</param>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="createdAtUtc">创建时间（UTC）。</param>
    /// <param name="initialSceneId">初始场景标识。</param>
    /// <returns>识别重复创建会议请求的回执。</returns>
    public static MeetingCreationReceipt Create(Guid creatorUserId, Guid requestId, Guid meetingId, DateTimeOffset createdAtUtc, string? initialSceneId = null) =>
        new(creatorUserId, requestId, meetingId, createdAtUtc) { InitialSceneId = initialSceneId };
    /// <summary>将记录标记为已删除。</summary>
    /// <param name="deletedAtUtc">已删除时间（UTC）。</param>
    public void MarkDeleted(DateTimeOffset deletedAtUtc) { State = MeetingCreationReceiptState.Deleted; MeetingId = null; ExpiresAtUtc = null; }
}
