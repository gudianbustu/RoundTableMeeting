namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

/// <summary>调用方提交的会议生命周期状态请求参数。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="LifecycleProof">生命周期凭据。</param>
public sealed record MeetingLifecycleStatusRequest(Guid MeetingId, string LifecycleProof)
{
    /// <inheritdoc/>
    public override string ToString() => "MeetingLifecycleStatusRequest { redacted }";
}
