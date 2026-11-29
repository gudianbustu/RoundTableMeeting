using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public sealed record StagedAttachmentFile(string StorageKey, long SizeBytes, string ContentHash, string MediaType);
