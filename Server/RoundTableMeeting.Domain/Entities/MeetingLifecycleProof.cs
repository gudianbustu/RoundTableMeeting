namespace RoundTableMeeting.Domain.Entities;

// Independent of member and connection rows so offline clients can confirm deletion.
/// <summary>用于查询会议生命周期的凭据。</summary>
public sealed class MeetingLifecycleProof : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>生命周期凭据的哈希值。</summary>
    public string ProofHash { get; private set; } = string.Empty;
    /// <summary>初始化用于查询会议生命周期的凭据。</summary>
    public MeetingLifecycleProof() { }
    /// <summary>创建记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="proofHash">生命周期凭据的哈希值。</param>
    /// <returns>用于查询会议生命周期的凭据。</returns>
    public static MeetingLifecycleProof Create(Guid meetingId, string proofHash)
    {
        if (meetingId == Guid.Empty || proofHash.Length != 64 || !proofHash.All(Uri.IsHexDigit))
            throw new ArgumentException("Lifecycle proof is invalid.");
        return new() { MeetingId = meetingId, ProofHash = proofHash };
    }
}
