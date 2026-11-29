using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>按当前参会者的可见范围查询历史消息和未读活动。</summary>
public interface IMessageHistoryService
{
    /// <summary>分页读取当前参会者可见的会议消息。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="request">消息分页请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的消息分页。</returns>
    Task<MessageOperationResult<MessagePageDto>> GetPageAsync(Guid meetingId, MessagePageRequest request, CancellationToken cancellationToken = default);
    /// <summary>按可见序号汇总参会者各会话的未读活动。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="afterSequence">起始序号（不含）。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的未读消息活动状态。</returns>
    Task<MessageOperationResult<UnreadActivityDto>> GetUnreadActivityAsync(Guid meetingId, long? afterSequence, CancellationToken ct = default);
}
