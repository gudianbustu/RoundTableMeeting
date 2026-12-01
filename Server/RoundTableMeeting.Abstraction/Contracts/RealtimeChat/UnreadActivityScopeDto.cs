namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述未读消息活动状态范围的数据。</summary>
/// <param name="Scope">范围。</param>
/// <param name="PeerParticipantId">对端参会者标识。</param>
/// <param name="Count">数量。</param>
/// <param name="LastSequence">最后一个序号。</param>
public sealed record UnreadActivityScopeDto(string Scope, Guid? PeerParticipantId, long Count, long LastSequence);
