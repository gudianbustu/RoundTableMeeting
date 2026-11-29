namespace RoundTableMeeting.Domain.AgentCollaboration;

/// <summary>Immutable metadata for rebuilding the exact context that was offered to an Agent. Agent上下文窗口。</summary>
public sealed record AgentContextWindow
{
    /// <summary>快照序号。</summary>
    public long SnapshotSequence { get; }
    /// <summary>候选首个序号。</summary>
    public long? CandidateFirstSequence { get; }
    /// <summary>候选最后一个序号。</summary>
    public long? CandidateLastSequence { get; }
    /// <summary>已投递首个序号。</summary>
    public long? DeliveredFirstSequence { get; }
    /// <summary>已投递最后一个序号。</summary>
    public long? DeliveredLastSequence { get; }
    /// <summary>声明的字符最大返回条数。</summary>
    public int DeclaredCharacterLimit { get; }
    /// <summary>已投递字符数量。</summary>
    public int DeliveredCharacterCount { get; }
    /// <summary>返回的内容是否已截断。</summary>
    public bool Truncated { get; }
    /// <summary>内容是否超出限制。</summary>
    public bool OverLimit { get; }
    /// <summary>返回的内容是否已截断消息数量。</summary>
    public int TruncatedMessageCount { get; }
    /// <summary>上下文格式版本。</summary>
    public string ContextFormatVersion { get; }

    /// <summary>初始化Agent上下文窗口。</summary>
    /// <param name="snapshotSequence">快照序号。</param>
    /// <param name="candidateFirstSequence">候选首个序号。</param>
    /// <param name="candidateLastSequence">候选最后一个序号。</param>
    /// <param name="deliveredFirstSequence">已投递首个序号。</param>
    /// <param name="deliveredLastSequence">已投递最后一个序号。</param>
    /// <param name="declaredCharacterLimit">声明的字符最大返回条数。</param>
    /// <param name="deliveredCharacterCount">已投递字符数量。</param>
    /// <param name="truncated">返回的内容是否已截断。</param>
    /// <param name="overLimit">内容是否超出限制。</param>
    /// <param name="truncatedMessageCount">返回的内容是否已截断消息数量。</param>
    /// <param name="contextFormatVersion">上下文格式版本。</param>
    public AgentContextWindow(long snapshotSequence, long? candidateFirstSequence, long? candidateLastSequence,
        long? deliveredFirstSequence, long? deliveredLastSequence, int declaredCharacterLimit,
        int deliveredCharacterCount, bool truncated, bool overLimit, int truncatedMessageCount, string contextFormatVersion)
    {
        if (snapshotSequence is < 0 or > 9007199254740991) throw new ArgumentOutOfRangeException(nameof(snapshotSequence));
        ArgumentOutOfRangeException.ThrowIfLessThan(declaredCharacterLimit, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(deliveredCharacterCount);
        ArgumentOutOfRangeException.ThrowIfNegative(truncatedMessageCount);
        if (string.IsNullOrWhiteSpace(contextFormatVersion) || contextFormatVersion.Length > 64)
            throw new ArgumentException("Context format version is required.", nameof(contextFormatVersion));
        if (snapshotSequence == 0)
        {
            if (candidateFirstSequence is not null || candidateLastSequence is not null || deliveredFirstSequence is not null
                || deliveredLastSequence is not null || deliveredCharacterCount != 0 || truncated || overLimit || truncatedMessageCount != 0)
                throw new ArgumentException("An empty snapshot cannot contain a delivery range.");
        }
        else if (candidateFirstSequence is not long first || candidateLastSequence is not long last
            || deliveredFirstSequence is not long deliveredFirst || deliveredLastSequence is not long deliveredLast
            || first < 1 || first > last || last != snapshotSequence || deliveredFirst < first
            || deliveredFirst > deliveredLast || deliveredLast != last || deliveredCharacterCount == 0
            || truncatedMessageCount != deliveredFirst - first)
            throw new ArgumentException("The fixed context range is inconsistent.");
        if (truncated != (truncatedMessageCount > 0) || overLimit != (deliveredCharacterCount > declaredCharacterLimit))
            throw new ArgumentException("The context budget metadata is inconsistent.");
        if (overLimit && deliveredFirstSequence != deliveredLastSequence)
            throw new ArgumentException("Only the final required message may exceed the character budget.");
        SnapshotSequence = snapshotSequence;
        CandidateFirstSequence = candidateFirstSequence;
        CandidateLastSequence = candidateLastSequence;
        DeliveredFirstSequence = deliveredFirstSequence;
        DeliveredLastSequence = deliveredLastSequence;
        DeclaredCharacterLimit = declaredCharacterLimit;
        DeliveredCharacterCount = deliveredCharacterCount;
        Truncated = truncated;
        OverLimit = overLimit;
        TruncatedMessageCount = truncatedMessageCount;
        ContextFormatVersion = contextFormatVersion;
    }
}
