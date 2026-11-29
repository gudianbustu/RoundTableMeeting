using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public interface IMessageEventRecoveryService { Task<bool> ResumeAsync(Guid deliveryId, CancellationToken cancellationToken = default); }
