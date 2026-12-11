using RoundTableMeeting.RoomChat.Domain.Entities;
namespace RoundTableMeeting.RoomChat.Domain.Repositories;

/// <summary>按会议、消息或上传请求查询附件元数据。</summary>
public interface IMeetingAttachmentRepository
{
    /// <summary>按会议和附件标识查找附件元数据。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="id">附件的唯一标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>匹配的附件；不存在时为 null。</returns>
    Task<MeetingAttachment?> FindAsync(Guid meetingId, Guid id, CancellationToken ct = default);
    /// <summary>按存储键查找会议附件记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="storageKey">附件在存储中的键。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>会议附件；没有匹配结果时为 null。</returns>
    Task<MeetingAttachment?> FindStorageAsync(Guid meetingId, string storageKey, CancellationToken ct = default);
    /// <summary>按会议、上传者和上传请求标识查找既有附件。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="requestId">请求标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>会议附件；没有匹配结果时为 null。</returns>
    Task<MeetingAttachment?> FindUploadAsync(Guid meetingId, Guid participantId, Guid requestId, CancellationToken ct = default);
    /// <summary>获取绑定到指定消息的附件列表。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="messageId">消息标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>按消息中附件顺序排列的附件记录。</returns>
    Task<IReadOnlyList<MeetingAttachment>> ForMessageAsync(Guid meetingId, Guid messageId, CancellationToken ct = default);
    /// <summary>查询已超过保留期限且可以清理的附件。</summary>
    /// <param name="before">仅选择早于此时间的记录。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>会议附件列表。</returns>
    Task<IReadOnlyList<MeetingAttachment>> ExpiredAsync(DateTimeOffset before, CancellationToken ct = default);
}
