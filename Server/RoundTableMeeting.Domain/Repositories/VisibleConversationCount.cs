using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Domain.Repositories;

public sealed record VisibleConversationCount(Guid? PeerParticipantId, long Count, long LastSequence);
