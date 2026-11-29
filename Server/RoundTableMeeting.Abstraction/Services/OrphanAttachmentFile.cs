using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public sealed record OrphanAttachmentFile(Guid MeetingId, string StorageKey);
