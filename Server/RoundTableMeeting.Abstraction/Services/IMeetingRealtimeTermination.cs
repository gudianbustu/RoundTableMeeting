using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public interface IMeetingRealtimeTermination
{
    Task NotifyAndTerminateAsync(Guid meetingId, DateTimeOffset deletedAtUtc, CancellationToken cancellationToken = default);
    Task NotifyDeletingAsync(Guid meetingId, CancellationToken cancellationToken = default);
    Task TerminateParticipantAsync(Guid meetingId, Guid participantId, CancellationToken cancellationToken = default);
}
