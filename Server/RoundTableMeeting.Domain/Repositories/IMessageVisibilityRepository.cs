using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Domain.Repositories;

public interface IMessageVisibilityRepository
{
    Task<IReadOnlyList<VisibleConversationCount>> CountIncomingAsync(Guid meetingId, Guid participantId, long after, long through, CancellationToken ct);
    Task<long> HighWatermarkAsync(Guid meetingId, Guid participantId, CancellationToken ct = default);
    Task<VisibleMessage?> FindAsync(Guid meetingId, Guid participantId, Guid messageId, long? through = null, CancellationToken ct = default);
    Task<IReadOnlyList<VisibleMessage>> PageAsync(Guid meetingId, Guid participantId, string scope, Guid? peer,
        long? before, long? after, long? through, int limit, CancellationToken ct = default, bool attachmentsOnly = false);
    Task<IReadOnlyList<ParticipantMessageView>> RecipientsAsync(Guid meetingId, Guid messageId, CancellationToken ct = default);
}
