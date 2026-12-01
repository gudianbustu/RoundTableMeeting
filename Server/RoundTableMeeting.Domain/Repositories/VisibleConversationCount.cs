using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Domain.Repositories;

/// <summary>可见会话数量。</summary>
/// <param name="PeerParticipantId">对端参会者标识。</param>
/// <param name="Count">数量。</param>
/// <param name="LastSequence">最后一个序号。</param>
public sealed record VisibleConversationCount(Guid? PeerParticipantId, long Count, long LastSequence);
