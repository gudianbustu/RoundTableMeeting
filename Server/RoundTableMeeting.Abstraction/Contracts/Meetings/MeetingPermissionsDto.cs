namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

public sealed record MeetingPermissionsDto(bool CanReadHistory, bool CanSend, bool CanSubscribe, bool CanInvite, bool CanEdit, bool CanDelete, bool CanLeave, long? VisibleThroughSequence, long MembershipRevision);
