using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.AgentCollaboration;

namespace RoundTableMeeting.RealtimeChat;

/// <inheritdoc/>
public sealed class MeetingRealtimeTermination(IHubContext<MeetingChatHub> hub, MeetingPresenceRegistry presence, IAgentConnectionRegistry agents, AgentActivityTracker? activityTracker = null) : IMeetingRealtimeTermination
{
    /// <inheritdoc/>
    public Task NotifyDeletingAsync(Guid meetingId, CancellationToken cancellationToken = default)
        => hub.Clients.Group(MeetingChatHub.Group(meetingId)).SendAsync("meetingDeleting", new { meetingId }, cancellationToken);

    /// <inheritdoc/>
    public async Task TerminateParticipantAsync(Guid meetingId, Guid participantId, CancellationToken cancellationToken = default)
    {
        foreach (var registration in agents.ListRegistrations(meetingId).Where(r => r.ParticipantId == participantId)) agents.Retire(registration);
        await hub.Clients.Group(MeetingChatHub.Group(meetingId)).SendAsync("membershipLeft", new { meetingId, participantId }, cancellationToken);
        var connections = presence.GetConnections(meetingId, new HashSet<Guid> { participantId });
        try
        {
            foreach (var connection in connections)
                await hub.Groups.RemoveFromGroupAsync(connection, MeetingChatHub.Group(meetingId), cancellationToken);
        }
        finally { presence.AbortParticipant(meetingId, participantId); }
        if (activityTracker?.TryMarkOfflineLocalNotification(meetingId, participantId) is { } offline)
        {
            if (offline.PrivateDto is { } privateOffline && offline.TargetParticipants is { Count: > 0 } peers)
            {
                var excluded = presence.GetConnections(meetingId, peers);
                var publicTarget = excluded.Count > 0
                    ? hub.Clients.GroupExcept(MeetingChatHub.Group(meetingId), excluded)
                    : hub.Clients.Group(MeetingChatHub.Group(meetingId));
                await publicTarget.SendAsync("agentActivityChangedV1", offline.Dto, cancellationToken);
                if (excluded.Count > 0)
                    await hub.Clients.Clients(excluded).SendAsync("agentActivityChangedV1", privateOffline, cancellationToken);
            }
            else
            {
                await hub.Clients.Group(MeetingChatHub.Group(meetingId)).SendAsync("agentActivityChangedV1", offline.Dto, cancellationToken);
            }
        }
    }

    /// <inheritdoc/>
    public async Task NotifyAndTerminateAsync(Guid meetingId, DateTimeOffset deletedAtUtc, CancellationToken cancellationToken = default)
    {
        activityTracker?.RemoveMeeting(meetingId);
        await hub.Clients.Group(MeetingChatHub.Group(meetingId)).SendAsync("meetingDeleted", new MeetingDeletedDto(meetingId, deletedAtUtc), cancellationToken);
        presence.AbortMeeting(meetingId);
        presence.RemoveMeeting(meetingId);
    }
}
