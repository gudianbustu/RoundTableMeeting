namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

public sealed record MeetingMembershipDto(Guid ParticipantId, string MembershipState, long? VisibleThroughSequence, long MembershipRevision);
