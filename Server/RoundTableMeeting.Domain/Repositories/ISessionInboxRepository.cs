using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Domain.Repositories;

/// <summary>查询和完成发送时已经授权的会话待办。</summary>
public interface ISessionInboxRepository
{
    /// <summary>游标读取限定为发送时已投递给当前成员代次且仍有效的消息。</summary>
    /// <param name="meetingId">本场会议。</param>
    /// <param name="participantId">已授权的接收身份。</param>
    /// <param name="messageIds">本页可见消息。</param>
    /// <param name="ct">取消信号。</param>
    /// <returns>本身份的消息标识和发送时确定的处理用途。</returns>
    Task<Dictionary<Guid, string>> ReadPurposesAsync(Guid meetingId, Guid participantId, Guid[] messageIds, CancellationToken ct);

    /// <summary>领取本次身份和代次仍然有效的退会待办。</summary>
    /// <param name="meetingId">当前会议。</param>
    /// <param name="participantId">请求领取的会话身份。</param>
    /// <param name="removalEpoch">凭据绑定的离场代次。</param>
    /// <param name="ct">查询取消信号。</param>
    /// <returns>仍待处理的指引；已撤销或离场时为空。</returns>
    Task<SessionLeaveDelivery?> PendingLeaveAsync(Guid meetingId, Guid participantId, long removalEpoch, CancellationToken ct);

    /// <summary>按可见序号读取本代次的待办；首次读取和重试均不改变状态。</summary>
    /// <param name="meetingId">所属会议。</param>
    /// <param name="participantId">收件人身份。</param>
    /// <param name="removalEpoch">当前凭据的离场代次。</param>
    /// <param name="limit">最多返回的条数。</param>
    /// <param name="ct">查询取消令牌。</param>
    /// <returns>当前身份可领取的待办。</returns>
    Task<IReadOnlyList<SessionInboxItem>> PendingAsync(Guid meetingId, Guid participantId, long removalEpoch, int limit, CancellationToken ct);

    /// <summary>确认或撤销指定待办，只匹配给定身份、代次和事件标识，允许重复操作。</summary>
    /// <param name="meetingId">所属会议。</param>
    /// <param name="participantId">收件人身份。</param>
    /// <param name="removalEpoch">当前凭据的离场代次。</param>
    /// <param name="eventIds">本次实际处理的单个或合并事件标识。</param>
    /// <param name="ct">查询取消令牌。</param>
    Task CompleteAsync(Guid meetingId, Guid participantId, long removalEpoch, IReadOnlyCollection<Guid> eventIds, CancellationToken ct);
}
