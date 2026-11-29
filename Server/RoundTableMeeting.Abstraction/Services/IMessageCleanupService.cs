using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public interface IMessageCleanupService { Task DeleteForMeetingAsync(Guid meetingId, CancellationToken cancellationToken = default); }
