using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Domain.Repositories;
/// <summary>查询会议、用户的参会记录和幂等创建回执。</summary>
public interface IMeetingRepository
{
    /// <summary>按主键查找会议，不限定会议的生命周期状态。</summary>
    /// <param name="id">会议的唯一标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>匹配的会议；不存在时为 null。</returns>
    Task<Meeting?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>按标识查找仍处于活动状态的会议。</summary>
    /// <param name="id">会议的唯一标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>会议；没有匹配结果时为 null。</returns>
    Task<Meeting?> FindActiveByIdAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>按入会码查找仍处于活动状态的会议。</summary>
    /// <param name="code">代码。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>会议；没有匹配结果时为 null。</returns>
    Task<Meeting?> FindActiveByCodeAsync(Guid code, CancellationToken cancellationToken = default);
    /// <summary>查询用户加入的会议，并返回每个会议对应的参会身份。</summary>
    /// <param name="userId">用户标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>会议及用户对应的参会身份列表。</returns>
    Task<IReadOnlyList<(Meeting Meeting, MeetingParticipant Participant)>> ListForUserAsync(Guid userId, CancellationToken cancellationToken = default);
    /// <summary>按房间汇总指定用户未完成的待办。</summary>
    /// <param name="userId">登录用户。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>各房间的待办数。</returns>
    Task<Dictionary<Guid, int>> CountTasksAsync(Guid userId, CancellationToken ct);
    /// <summary>在当前账号的在会目录中移动一个会议。</summary>
    /// <param name="userId">当前账号标识。</param>
    /// <param name="meetingId">要移动的会议。</param>
    /// <param name="targetId">参照会议。</param>
    /// <param name="after">是否排在参照会议之后。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>移动会议的操作结果。</returns>
    Task<bool> MoveForUserAsync(Guid userId, Guid meetingId, Guid targetId, bool after, CancellationToken ct);
    /// <summary>按创建者和创建请求标识查找已有回执。</summary>
    /// <param name="creatorUserId">创建者用户标识。</param>
    /// <param name="requestId">请求标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>识别重复创建会议请求的回执；没有匹配结果时为 null。</returns>
    Task<MeetingCreationReceipt?> FindReceiptAsync(Guid creatorUserId, Guid requestId, CancellationToken cancellationToken = default);
    /// <summary>列出已进入删除流程的会议。</summary>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>会议列表。</returns>
    Task<IReadOnlyList<Meeting>> ListDeletingAsync(CancellationToken cancellationToken = default);
    /// <summary>查找会议对应的有效创建回执。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>识别重复创建会议请求的回执；没有匹配结果时为 null。</returns>
    Task<MeetingCreationReceipt?> FindActiveReceiptByMeetingIdAsync(Guid meetingId, CancellationToken cancellationToken = default);
    /// <summary>查找已删除会议中到期的创建回执。</summary>
    /// <param name="nowUtc">当前时间（UTC）。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>识别重复创建会议请求的回执列表。</returns>
    Task<IReadOnlyList<MeetingCreationReceipt>> ListExpiredDeletedReceiptsAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken = default);
}
