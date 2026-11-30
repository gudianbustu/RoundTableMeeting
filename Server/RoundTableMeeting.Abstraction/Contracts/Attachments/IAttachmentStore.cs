using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>按会议隔离保存附件文件，提供读写和清理能力。</summary>
public interface IAttachmentStore
{
    /// <summary>将输入流写入会议的附件存储。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="source">用于读取上传内容的数据流。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>暂存文件的存储键、字节数、内容哈希和媒体类型。</returns>
    Task<StagedAttachmentFile> WriteAsync(Guid meetingId, Stream source, CancellationToken ct);
    /// <summary>打开存储中的附件内容。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="storageKey">附件在存储中的键。</param>
    /// <returns>附件的可读流。</returns>
    Stream Open(Guid meetingId, string storageKey);
    /// <summary>按存储键删除指定会议中的附件文件。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="storageKey">附件在存储中的键。</param>
    void Delete(Guid meetingId, string storageKey);
    /// <summary>删除该会议在附件存储中占用的文件。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    Task DeleteMeetingAsync(Guid meetingId, CancellationToken ct);
    /// <summary>列出早于指定时间的存储文件以便核对残留数据。</summary>
    /// <param name="before">仅选择早于此时间的记录。</param>
    /// <returns>符合时间条件的候选文件列表，调用方需核对附件记录后再清理。</returns>
    IReadOnlyList<OrphanAttachmentFile> ListOldFiles(DateTimeOffset before);
}
