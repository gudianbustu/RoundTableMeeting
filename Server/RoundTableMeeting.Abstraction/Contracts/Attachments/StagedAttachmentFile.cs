using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>暂存附件文件。</summary>
/// <param name="StorageKey">附件在存储中的键。</param>
/// <param name="SizeBytes">大小字节数。</param>
/// <param name="ContentHash">正文哈希值。</param>
/// <param name="MediaType">媒体类型。</param>
public sealed record StagedAttachmentFile(string StorageKey, long SizeBytes, string ContentHash, string MediaType);
