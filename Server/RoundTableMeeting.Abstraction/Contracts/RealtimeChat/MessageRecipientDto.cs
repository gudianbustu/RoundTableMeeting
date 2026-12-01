namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述消息接收者的数据。</summary>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="DisplayName">显示名。</param>
public sealed record MessageRecipientDto(Guid ParticipantId, string DisplayName);
