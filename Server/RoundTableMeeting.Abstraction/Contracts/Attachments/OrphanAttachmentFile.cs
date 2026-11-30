using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>未关联的附件文件。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="StorageKey">附件在存储中的键。</param>
public sealed record OrphanAttachmentFile(Guid MeetingId, string StorageKey);
