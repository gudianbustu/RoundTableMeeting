using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public interface IAttachmentService
{
    Task<AttachmentDto> UploadAsync(Guid meetingId, Guid uploadRequestId, string name, Stream content, CancellationToken ct = default);
    Task<AttachmentPageDto> ListAsync(Guid meetingId, MessagePageRequest request, CancellationToken ct = default);
    Task<AttachmentDownload> OpenAsync(Guid meetingId, Guid attachmentId, CancellationToken ct = default);
}
