using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Domain.UnitOfWork;
namespace RoundTableMeeting.RealtimeChat;

public sealed class AttachmentMeetingCleanup(IAttachmentStore store, IMeetingFileTransferGate transfers) : IMeetingDeletionResourceCleanup
{
    public async Task DeleteForMeetingAsync(Guid meetingId, CancellationToken cancellationToken = default)
    {
        await transfers.CancelAndDrainAsync(meetingId, cancellationToken);
        await store.DeleteMeetingAsync(meetingId, cancellationToken);
    }
}
