namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>会话当前可处理的一批投递。</summary>
/// <param name="Deliveries">按本身份的可见顺序排列，重新领取保留原事件标识。</param>
/// <param name="MayHaveMore">底层读取达到批次上限；整批撤销时应立即再读。</param>
/// <param name="Leave">优先于聊天待办的退会指引。</param>
public sealed record PendingSessionEvents(IReadOnlyList<MeetingDelivery<SessionPrompt>> Deliveries, bool MayHaveMore, LeaveInstruction? Leave = null);
