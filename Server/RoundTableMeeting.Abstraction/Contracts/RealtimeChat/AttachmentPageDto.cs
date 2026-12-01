namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述附件分页的数据。</summary>
/// <param name="Items">条目列表。</param>
/// <param name="NextBeforeSequence">向更早消息翻页使用的上界序号。</param>
public sealed record AttachmentPageDto(IReadOnlyList<AttachmentListItemDto> Items, long? NextBeforeSequence);
