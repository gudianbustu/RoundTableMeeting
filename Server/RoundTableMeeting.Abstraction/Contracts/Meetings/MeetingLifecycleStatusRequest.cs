namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

public sealed record MeetingLifecycleStatusRequest(Guid MeetingId, string LifecycleProof)
{
    public override string ToString() => "MeetingLifecycleStatusRequest { redacted }";
}
