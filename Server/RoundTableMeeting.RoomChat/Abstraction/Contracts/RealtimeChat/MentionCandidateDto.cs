namespace RoundTableMeeting.RoomChat.Abstraction.Contracts.RealtimeChat;

/// <summary>描述提及候选的数据。</summary>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="StartOffset">起始偏移量。</param>
/// <param name="Length">长度。</param>
public sealed record MentionCandidateDto(Guid ParticipantId, int StartOffset, int Length);
