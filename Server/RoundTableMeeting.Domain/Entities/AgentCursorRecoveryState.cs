namespace RoundTableMeeting.Domain.Entities;

public sealed partial class AgentContextCursor
{
    /// <summary>当前连接标识。</summary>
    public Guid? CurrentConnectionId { get; private set; }
    /// <summary>用于区分新旧连接的代次。</summary>
    public long ConnectionGeneration { get; private set; }
    /// <summary>首个加入快照序号。</summary>
    public long FirstJoinSnapshotSequence { get; private set; }
    /// <summary>所需的可靠性模式。</summary>
    public string RequiredReliabilityMode { get; private set; } = "explicit_ack_v1";
    /// <summary>活动状态修订号。</summary>
    public long ActivityRevision { get; private set; }
    /// <summary>活动状态状态最近变化的时间UTC。</summary>
    public DateTimeOffset ActivityChangedAtUtc { get; private set; }

    /// <summary>获取下一次连接使用的代次。</summary>
    /// <returns>获取下一次连接使用的代次对应的序号。</returns>
    public long NextConnectionGeneration()
    {
        if (ConnectionGeneration == MaximumSequence) throw new InvalidOperationException("Connection generation is exhausted.");
        return ConnectionGeneration + 1;
    }

    /// <summary>更新游标当前指向的连接及连接代次。</summary>
    /// <param name="connection">连接。</param>
    /// <param name="now">本次操作使用的时间。</param>
    public void AssignConnection(AgentConnectionSession connection, DateTimeOffset now)
    {
        if (connection.MeetingId != MeetingId || connection.ParticipantId != ParticipantId
            || connection.ConnectionGeneration != NextConnectionGeneration()) throw new InvalidOperationException("Connection ownership does not match the cursor.");
        if (connection.ReliabilityMode != RequiredReliabilityMode)
            throw new InvalidOperationException("A reliable participant cannot be downgraded.");
        EnsureUpdateTime(now);
        CurrentConnectionId = connection.ID;
        ConnectionGeneration = connection.ConnectionGeneration;
        UpdatedAtUtc = now;
    }

    /// <summary>将确认位置推进到指定序号。</summary>
    /// <param name="sequence">序号。</param>
    /// <param name="now">本次操作使用的时间。</param>
    /// <returns>成功完成将确认位置推进到指定序号时为 true。</returns>
    public bool ConfirmThrough(long sequence, DateTimeOffset now) =>
        AdvanceDeliveredThrough(Math.Max(DeliveredThroughSequence, sequence), now);

    /// <summary>记录活动变化时间并推进修订号。</summary>
    /// <param name="now">本次操作使用的时间。</param>
    public void RecordActivityChange(DateTimeOffset now)
    {
        if (now < ActivityChangedAtUtc) throw new ArgumentOutOfRangeException(nameof(now));
        if (ActivityRevision == MaximumSequence) throw new InvalidOperationException("Activity revision is exhausted.");
        ActivityRevision++;
        ActivityChangedAtUtc = now;
    }
}
