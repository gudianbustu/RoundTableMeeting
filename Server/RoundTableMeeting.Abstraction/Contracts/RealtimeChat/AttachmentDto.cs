namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述附件的数据。</summary>
/// <param name="AttachmentId">附件标识。</param>
/// <param name="Name">名称。</param>
/// <param name="SizeBytes">大小字节数。</param>
/// <param name="MediaType">媒体类型。</param>
/// <param name="State">状态。</param>
public sealed record AttachmentDto(Guid AttachmentId, string Name, long SizeBytes, string MediaType, string State);
