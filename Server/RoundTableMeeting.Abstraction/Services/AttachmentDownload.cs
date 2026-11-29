using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public sealed record AttachmentDownload(Stream Content, string Name, string MediaType, long SizeBytes);
