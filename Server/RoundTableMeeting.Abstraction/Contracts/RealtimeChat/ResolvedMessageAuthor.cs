using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>已解析的消息发送者。</summary>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="DisplayName">显示名。</param>
/// <param name="Kind">类别。</param>
public sealed record ResolvedMessageAuthor(Guid? ParticipantId, string DisplayName, MessageAuthorKind Kind);
