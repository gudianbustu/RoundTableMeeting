using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Domain.Repositories;

/// <summary>查询会议删除、成员离开和生命周期凭据的持久化记录。</summary>
public interface IMeetingLifecycleRepository
{
    /// <summary>查询会议删除操作记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>会议删除操作；没有匹配结果时为 null。</returns>
    Task<MeetingDeletionOperation?> FindDeletionAsync(Guid meetingId, CancellationToken cancellationToken = default);
    /// <summary>按会议、参会者和操作标识查询离会回执。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="operationId">用于识别重复操作的标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>参会者离会的幂等操作记录；没有匹配结果时为 null。</returns>
    Task<MeetingLeaveOperation?> FindLeaveAsync(Guid meetingId, Guid participantId, Guid operationId, CancellationToken cancellationToken = default);
    /// <summary>列出指定会议的离会操作记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>参会者离会的幂等操作记录列表。</returns>
    Task<IReadOnlyList<MeetingLeaveOperation>> ListLeavesAsync(Guid meetingId, CancellationToken cancellationToken = default);
    /// <summary>核对会议是否存在与给定哈希匹配的凭据。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="proofHash">生命周期凭据的哈希值。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>凭据与会议匹配时为 true。</returns>
    Task<bool> HasProofAsync(Guid meetingId, string proofHash, CancellationToken cancellationToken = default);
}
