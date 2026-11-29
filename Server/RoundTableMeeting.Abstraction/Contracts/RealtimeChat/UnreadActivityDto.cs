namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述未读消息活动状态的数据。</summary>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="ThroughSequence">截止序号（含）。</param>
/// <param name="Scopes">范围列表。</param>
public sealed record UnreadActivityDto(Guid ParticipantId, long ThroughSequence, IReadOnlyList<UnreadActivityScopeDto> Scopes);
