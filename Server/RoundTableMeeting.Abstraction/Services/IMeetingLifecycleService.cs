using RoundTableMeeting.Abstraction.Contracts.Meetings;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>管理参会身份的生命周期查询凭据，并提供成员和会议状态查询。</summary>
public interface IMeetingLifecycleService
{
    // Trusted adapters call this only after authenticating the stable participant identity.
    /// <summary>为已验证身份的参会者签发会议生命周期查询凭据。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>可用于后续状态查询的凭据；无法签发时为 null。</returns>
    Task<string?> IssueProofAsync(Guid meetingId, Guid participantId, CancellationToken cancellationToken = default);
    /// <summary>查询用户在会议中的成员状态。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="userId">用户标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>成员状态值；未找到对应成员时为 null。</returns>
    Task<string?> GetMemberStateAsync(Guid meetingId, Guid userId, CancellationToken cancellationToken = default);
    /// <summary>用请求中的凭据核对并查询会议生命周期状态。</summary>
    /// <param name="request">会议生命周期状态请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>允许查询时的会议状态；凭据或目标无效时为 null。</returns>
    Task<MeetingLifecycleStatusDto?> GetStatusAsync(MeetingLifecycleStatusRequest request, CancellationToken cancellationToken = default);
}
