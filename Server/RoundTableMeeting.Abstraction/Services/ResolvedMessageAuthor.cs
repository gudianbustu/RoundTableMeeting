using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public sealed record ResolvedMessageAuthor(Guid? ParticipantId, string DisplayName, MessageAuthorKind Kind);
