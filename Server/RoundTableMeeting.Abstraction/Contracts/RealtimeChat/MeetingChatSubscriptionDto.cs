namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述会议聊天订阅的数据。</summary>
/// <param name="OnlineParticipantIds">在线参会者标识列表。</param>
/// <param name="HighWatermarkSequence">已分配的最大可见序号序号。</param>
/// <param name="AgentActivities">Agent活动状态列表。</param>
public sealed record MeetingChatSubscriptionDto(IReadOnlyList<Guid> OnlineParticipantIds, long HighWatermarkSequence, IReadOnlyList<AgentActivityDto> AgentActivities);
