using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.RealtimeChat;

namespace RoundTableMeeting.AgentCollaboration;

/// <inheritdoc/>
public sealed class AgentActivityNotifier(
    MemberStateEvents events,
    IMeetingRealtimeGate gate,
    ILogger<AgentActivityNotifier> logger) : IAgentActivityNotifier
{
    /// <inheritdoc/>
    public Task NotifyAsync(AgentActivityDto activity, bool notifyPresence = false, CancellationToken cancellationToken = default)
        => PublishCoreAsync(activity, targetParticipants: null, privateActivity: null, notifyPresence, cancellationToken);

    /// <inheritdoc/>
    public Task NotifyParticipantsAsync(AgentActivityDto activity, IReadOnlySet<Guid> participantIds, CancellationToken cancellationToken = default)
        => PublishCoreAsync(activity, targetParticipants: participantIds, privateActivity: null, notifyPresence: false, cancellationToken);

    /// <inheritdoc/>
    public Task NotifyPublicAndPrivateAsync(AgentActivityDto publicActivity, AgentActivityDto privateActivity, IReadOnlySet<Guid> privateParticipantIds, CancellationToken cancellationToken = default)
        => PublishCoreAsync(publicActivity, targetParticipants: privateParticipantIds, privateActivity: privateActivity, notifyPresence: false, cancellationToken);

    private async Task PublishCoreAsync(AgentActivityDto activity, IReadOnlySet<Guid>? targetParticipants, AgentActivityDto? privateActivity, bool notifyPresence, CancellationToken cancellationToken)
    {
        try
        {
            using var lease = await gate.AcquireSharedAsync(activity.MeetingId, cancellationToken);
            if (lease is null) return;
            var privateOnly = targetParticipants is not null && privateActivity is null
                || activity.Scope == AgentActivityTracker.PrivateScope;
            if (privateOnly && targetParticipants is null && activity.PeerParticipantId is Guid peer)
                targetParticipants = new HashSet<Guid> { activity.ParticipantId, peer };
            var presence = notifyPresence && !privateOnly
                ? new ParticipantPresenceDto(activity.ParticipantId,
                    activity.State is "disconnected" or AgentActivityTracker.OfflineState || activity.Reason == "activating" ? "offline" : "online",
                    activity.ChangedAt)
                : null;
            await events.PublishAsync(activity.MeetingId, activity.ParticipantId, presence,
                privateOnly ? null : activity, privateOnly ? activity : privateActivity, targetParticipants, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Failed to publish Agent activity. MeetingId: {MeetingId}, ParticipantId: {ParticipantId}, State: {State}, ExceptionType: {ExceptionType}",
                activity.MeetingId, activity.ParticipantId, activity.State, exception.GetType().Name);
        }
    }
}
