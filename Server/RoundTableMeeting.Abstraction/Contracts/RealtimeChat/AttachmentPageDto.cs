namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record AttachmentPageDto(IReadOnlyList<AttachmentListItemDto> Items, long? NextBeforeSequence);
