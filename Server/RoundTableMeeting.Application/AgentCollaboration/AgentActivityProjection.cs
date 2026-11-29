using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Application.AgentCollaboration;

// This payload has no clock or registry dependency. Equal revisions must project equal
// visible facts, even when the read happens after a lease deadline or a registry loss.
internal sealed record AgentActivityPayload(string State, Guid? ActiveTaskId, string? FailureCode,
    string Reason, bool? RetryExhausted, DateTimeOffset? NextRetryAt, string? ConnectionDisposition)
{
    public static AgentActivityPayload Build(AgentConnectionSession? connection)
    {
        var disposition = connection is null ? null : connection.BindingVersion > 1 ? "resumed"
            : connection.ConnectionGeneration > 1 ? "taken_over" : "created";
        if (connection is null || connection.State is AgentConnectionState.Disconnected or AgentConnectionState.Superseded)
            return new("disconnected", null, null, connection?.DisconnectReason ?? "connection_disconnected", null, null, disposition);
        if (connection.State == AgentConnectionState.Activating)
            return new("blocked", null, null, "activating", null, null, disposition);
        return new("waiting", null, null, "waiting", null, null, disposition);
    }

    public AgentActivityDto ToDto(AgentContextCursor cursor) => new(cursor.MeetingId, cursor.ParticipantId, State,
        ActiveTaskId, FailureCode, cursor.ActivityChangedAtUtc)
    { Revision = cursor.ActivityRevision, Reason = Reason, RetryExhausted = RetryExhausted, NextRetryAt = NextRetryAt, ConnectionDisposition = ConnectionDisposition };
}
