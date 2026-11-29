using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>恢复处理活动会议中被暂停的事件投递。</summary>
public interface IMessageEventRecoveryService {
    /// <summary>将仍属于活动会议的已暂停投递恢复为待处理。</summary>
    /// <param name="deliveryId">投递标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>成功恢复投递时为 true。</returns>
    Task<bool> ResumeAsync(Guid deliveryId, CancellationToken cancellationToken = default); }
