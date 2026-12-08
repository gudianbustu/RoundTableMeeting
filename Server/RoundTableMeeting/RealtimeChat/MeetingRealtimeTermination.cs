using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.AgentCollaboration;

namespace RoundTableMeeting.RealtimeChat;

/// <inheritdoc/>
public sealed class MeetingRealtimeTermination(MeetingPresenceRegistry presence, IAgentConnectionRegistry agents, MemberStateEvents stateEvents, AgentActivityTracker? activityTracker = null) : IMeetingRealtimeTermination
{
    /// <inheritdoc/>
    public async Task TerminateParticipantAsync(Guid meetingId, Guid participantId, Guid factId, CancellationToken cancellationToken = default)
    {
        foreach (var registration in agents.ListRegistrations(meetingId).Where(r => r.ParticipantId == participantId)) agents.Retire(registration);
        presence.AbortParticipant(meetingId, participantId);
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
