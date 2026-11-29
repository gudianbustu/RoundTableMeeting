using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public interface IMessageHistoryService
{
    Task<MessageOperationResult<MessagePageDto>> GetPageAsync(Guid meetingId, MessagePageRequest request, CancellationToken cancellationToken = default);
    Task<MessageOperationResult<UnreadActivityDto>> GetUnreadActivityAsync(Guid meetingId, long? afterSequence, CancellationToken ct = default);
}
