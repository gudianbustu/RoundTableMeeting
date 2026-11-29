namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record AttachmentListItemDto(AttachmentDto Attachment, Guid MessageId, long Sequence, MessageAuthorDto Author, DateTimeOffset CreatedAt);
