namespace RoundTableMeeting.Domain.Entities;

/// <summary>参会者离会的幂等操作记录。</summary>
public sealed class MeetingLeaveOperation : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>参会者标识。</summary>
    public Guid ParticipantId { get; private set; }
    /// <summary>用于识别重复操作的标识。</summary>
    public Guid OperationId { get; private set; }
    /// <summary>成员可见的最后序号。</summary>
    public long VisibleThroughSequence { get; private set; }
    /// <summary>成员关系修订号。</summary>
    public long MembershipRevision { get; private set; }
    /// <summary>初始化参会者离会的幂等操作记录。</summary>
    public MeetingLeaveOperation() { }
    /// <summary>创建记录。</summary>
    /// <param name="participant">参会者。</param>
    /// <param name="operationId">用于识别重复操作的标识。</param>
    /// <returns>参会者离会的幂等操作记录。</returns>
    public static MeetingLeaveOperation Create(MeetingParticipant participant, Guid operationId)
    {
        if (operationId == Guid.Empty || participant.LeftThroughSequence is null)
            throw new ArgumentException("A completed leave operation is required.");
        return new() { MeetingId = participant.MeetingId, ParticipantId = participant.ID, OperationId = operationId,
            VisibleThroughSequence = participant.LeftThroughSequence.Value, MembershipRevision = participant.MembershipRevision };
    }
}
