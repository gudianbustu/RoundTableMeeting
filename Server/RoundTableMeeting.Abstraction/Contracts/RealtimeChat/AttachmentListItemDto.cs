namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述附件列表条目的数据。</summary>
/// <param name="Attachment">附件。</param>
/// <param name="MessageId">消息标识。</param>
/// <param name="Sequence">序号。</param>
/// <param name="Author">发送者。</param>
/// <param name="CreatedAt">记录已创建时间。</param>
public sealed record AttachmentListItemDto(AttachmentDto Attachment, Guid MessageId, long Sequence, MessageAuthorDto Author, DateTimeOffset CreatedAt);
