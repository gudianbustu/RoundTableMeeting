namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record AttachmentDto(Guid AttachmentId, string Name, long SizeBytes, string MediaType, string State);
