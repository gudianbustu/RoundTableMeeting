using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>处理参会者的附件上传、访问校验和附件列表查询。</summary>
public interface IAttachmentService
{
    /// <summary>接收并保存会议附件。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="uploadRequestId">上传请求标识。</param>
    /// <param name="name">目标名称。</param>
    /// <param name="content">用于读取上传内容的数据流。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>附件。</returns>
    Task<AttachmentDto> UploadAsync(Guid meetingId, Guid uploadRequestId, string name, Stream content, CancellationToken ct = default);
    /// <summary>按当前身份分页读取会议中的附件。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="request">消息分页请求。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含附件条目和翻页信息的结果。</returns>
    Task<AttachmentPageDto> ListAsync(Guid meetingId, MessagePageRequest request, CancellationToken ct = default);
    /// <summary>打开存储中的附件内容。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="attachmentId">附件标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>附件下载。</returns>
    Task<AttachmentDownload> OpenAsync(Guid meetingId, Guid attachmentId, CancellationToken ct = default);
}
