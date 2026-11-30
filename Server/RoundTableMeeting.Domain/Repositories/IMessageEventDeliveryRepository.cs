using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Repositories;

/// <summary>读取事件投递及其所属会议的状态。</summary>
public interface IMessageEventDeliveryRepository
{
    /// <summary>读取可供当前工作单元修改的投递和所属会议的生命周期状态。</summary>
    /// <param name="deliveryId">投递标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>投递及会议状态；投递或关联记录不存在时为空。</returns>
    Task<(MessageEventDelivery Delivery, MeetingLifecycleState MeetingState)?> FindWithMeetingAsync(Guid deliveryId, CancellationToken ct);
}
