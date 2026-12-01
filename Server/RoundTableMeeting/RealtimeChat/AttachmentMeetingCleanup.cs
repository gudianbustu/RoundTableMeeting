using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Domain.UnitOfWork;
namespace RoundTableMeeting.RealtimeChat;

/// <summary>附件会议清理。</summary>
/// <param name="store">附件存储。</param>
/// <param name="transfers">会议文件传输并发访问控制。</param>
public sealed class AttachmentMeetingCleanup(IAttachmentStore store, IMeetingFileTransferGate transfers) : IMeetingDeletionResourceCleanup
{
    /// <inheritdoc/>
    public async Task DeleteForMeetingAsync(Guid meetingId, CancellationToken cancellationToken = default)
    {
        await transfers.CancelAndDrainAsync(meetingId, cancellationToken);
        await store.DeleteMeetingAsync(meetingId, cancellationToken);
    }
}
