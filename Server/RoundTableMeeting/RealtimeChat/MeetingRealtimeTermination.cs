using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.AgentCollaboration;

namespace RoundTableMeeting.RealtimeChat;

/// <inheritdoc/>
public sealed class MeetingRealtimeTermination(IHubContext<MeetingChatHub> hub, MeetingPresenceRegistry presence, IAgentConnectionRegistry agents, IServiceScopeFactory scopes, MemberStateEvents stateEvents, AgentActivityTracker? activityTracker = null) : IMeetingRealtimeTermination
{
    /// <inheritdoc/>
    public async Task TerminateParticipantAsync(Guid meetingId, Guid participantId, Guid factId, CancellationToken cancellationToken = default)
    {
        foreach (var registration in agents.ListRegistrations(meetingId).Where(r => r.ParticipantId == participantId)) agents.Retire(registration);
        var connections = presence.GetConnections(meetingId, new HashSet<Guid> { participantId });
        try
        {
            using var scope = scopes.CreateScope();
            var bus = scope.ServiceProvider.GetRequiredService<IEventBus>();
            var dispatcher = scope.ServiceProvider.GetRequiredService<WebEventDispatcher>();
            foreach (var connection in connections)
            {
                if (dispatcher.Find(connection) is not { } binding) continue;
                if (await bus.Web.ClosureAsync(binding, factId, cancellationToken) is { } closure)
                    await hub.Clients.Client(connection).SendAsync("meetingEvent", new ParticipationDelivery(closure.EventId,
                        meetingId, participantId, closure.Type, new(closure.SubjectId)), cancellationToken);
            }
            foreach (var connection in connections)
                await hub.Groups.RemoveFromGroupAsync(connection, MeetingChatHub.Group(meetingId), cancellationToken);
        }
        finally { presence.AbortParticipant(meetingId, participantId); }
        if (activityTracker?.TryMarkOfflineLocalNotification(meetingId, participantId) is { } offline)
        {
            await stateEvents.PublishAsync(meetingId, participantId, null, offline.Dto, offline.PrivateDto,
                offline.TargetParticipants?.ToHashSet(), cancellationToken);
        }
    }

    /// <inheritdoc/>
    public void TerminateMeeting(Guid meetingId)
    {
        activityTracker?.RemoveMeeting(meetingId);
        presence.AbortMeeting(meetingId);
        presence.RemoveMeeting(meetingId);
    }
}
