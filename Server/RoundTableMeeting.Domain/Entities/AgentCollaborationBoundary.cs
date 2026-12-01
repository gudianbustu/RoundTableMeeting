namespace RoundTableMeeting.Domain.Entities;

/// <summary>Persisted deployment boundary for Agent-authored task triggers. Agent协作边界。</summary>
public sealed class AgentCollaborationBoundary : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>Agent触发起始序号。</summary>
    public long AgentTriggerStartSequence { get; private set; }

    private AgentCollaborationBoundary() { }

    /// <summary>创建记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="agentTriggerStartSequence">Agent触发起始序号。</param>
    /// <returns>Agent协作边界。</returns>
    public static AgentCollaborationBoundary Create(Guid meetingId, long agentTriggerStartSequence = 0)
    {
        if (meetingId == Guid.Empty) throw new ArgumentException("Meeting is required.", nameof(meetingId));
        if (agentTriggerStartSequence is < 0 or > 9_007_199_254_740_991)
            throw new ArgumentOutOfRangeException(nameof(agentTriggerStartSequence));
        return new AgentCollaborationBoundary
        {
            MeetingId = meetingId,
            AgentTriggerStartSequence = agentTriggerStartSequence
        };
    }
}
