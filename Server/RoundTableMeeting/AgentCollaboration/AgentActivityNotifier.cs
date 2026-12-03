using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.RealtimeChat;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.AgentCollaboration;

/// <inheritdoc/>
public sealed class AgentActivityNotifier(
    IHubContext<MeetingChatHub> hub,
    IServiceScopeFactory scopes,
    IMeetingRealtimeGate gate,
    ILogger<AgentActivityNotifier> logger,
    MeetingPresenceRegistry? presence = null) : IAgentActivityNotifier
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
            await using var scope = scopes.CreateAsyncScope();
            if (await scope.ServiceProvider.GetRequiredService<IMeetingRepository>()
                .FindActiveByIdAsync(activity.MeetingId, cancellationToken) is null) return;
            if (privateActivity is not null && targetParticipants is { Count: > 0 })
            {
                var excluded = presence is null ? Array.Empty<string>() : presence.GetConnections(activity.MeetingId, targetParticipants);
                var publicTarget = excluded.Count > 0
                    ? hub.Clients.GroupExcept(MeetingChatHub.Group(activity.MeetingId), excluded)
                    : hub.Clients.Group(MeetingChatHub.Group(activity.MeetingId));
                await publicTarget.SendAsync("agentActivityChangedV1", activity, cancellationToken);
                if (excluded.Count > 0)
                    await hub.Clients.Clients(excluded).SendAsync("agentActivityChangedV1", privateActivity, cancellationToken);
                return;
            }
            if (targetParticipants is not null || string.Equals(activity.Scope, AgentActivityTracker.PrivateScope, StringComparison.Ordinal))
            {
                if (presence is not null)
                {
                    var recipients = targetParticipants;
                    if (recipients is null && activity.PeerParticipantId is Guid peerId)
                        recipients = new HashSet<Guid> { activity.ParticipantId, peerId };
                    if (recipients is { Count: > 0 })
                    {
                        var connections = presence.GetConnections(activity.MeetingId, recipients);
                        if (connections.Count > 0)
                            await hub.Clients.Clients(connections).SendAsync("agentActivityChangedV1", activity, cancellationToken);
                    }
                }
                return;
            }
            var group = hub.Clients.Group(MeetingChatHub.Group(activity.MeetingId));
            await group.SendAsync("agentActivityChangedV1", activity, cancellationToken);
            if (notifyPresence)
            {
                await group.SendAsync("participantPresenceChanged",
                    new ParticipantPresenceDto(activity.ParticipantId,
                        activity.State is "disconnected" or AgentActivityTracker.OfflineState || activity.Reason == "activating" ? "offline" : "online",
                        activity.ChangedAt),
                    cancellationToken);
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Failed to publish Agent activity. MeetingId: {MeetingId}, ParticipantId: {ParticipantId}, State: {State}, ExceptionType: {ExceptionType}",
                activity.MeetingId, activity.ParticipantId, activity.State, exception.GetType().Name);
        }
    }
}
