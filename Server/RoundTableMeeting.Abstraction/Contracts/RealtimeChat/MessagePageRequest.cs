namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>调用方提交的消息分页请求参数。</summary>
/// <param name="BeforeSequence">上界序号（不含）。</param>
/// <param name="AfterSequence">起始序号（不含）。</param>
/// <param name="ThroughSequence">截止序号（含）。</param>
/// <param name="Limit">最大返回条数。</param>
/// <param name="Scope">范围。</param>
/// <param name="PeerParticipantId">对端参会者标识。</param>
public sealed record MessagePageRequest(long? BeforeSequence = null, long? AfterSequence = null, long? ThroughSequence = null, int? Limit = null, string Scope = "all", Guid? PeerParticipantId = null);
