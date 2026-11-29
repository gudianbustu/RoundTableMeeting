namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述会议聊天订阅访问权限的数据。</summary>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="HighWatermarkSequence">已分配的最大可见序号序号。</param>
public sealed record MeetingChatSubscriptionAccessDto(Guid ParticipantId, long HighWatermarkSequence);
