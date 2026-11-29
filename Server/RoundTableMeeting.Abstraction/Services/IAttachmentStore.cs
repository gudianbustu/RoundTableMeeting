using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public interface IAttachmentStore
{
    Task<StagedAttachmentFile> WriteAsync(Guid meetingId, Stream source, CancellationToken ct);
    Stream Open(Guid meetingId, string storageKey);
    void Delete(Guid meetingId, string storageKey);
    Task DeleteMeetingAsync(Guid meetingId, CancellationToken ct);
    IReadOnlyList<OrphanAttachmentFile> ListOldFiles(DateTimeOffset before);
}
