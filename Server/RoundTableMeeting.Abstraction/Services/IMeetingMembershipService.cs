using RoundTableMeeting.Abstraction.Contracts.Meetings;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>处理参会者主动离会和请求移除成员的操作。</summary>
public interface IMeetingMembershipService
{
    /// <summary>按请求者权限，将指定参会者移出会议。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="requesterUserId">发起操作的用户标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="operationId">用于识别重复操作的标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>操作状态和被移除参会者的成员状态。</returns>
    Task<MeetingOperationResult<MeetingMembershipDto>> RemoveAsync(Guid meetingId, Guid requesterUserId, Guid participantId, Guid operationId, CancellationToken ct);
    // Caller must authenticate participantId; the use case still checks meeting membership and creator rules.
    /// <summary>按操作标识为参会者办理离会。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="operationId">用于识别重复操作的标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态和离会后的成员信息。</returns>
    Task<MeetingOperationResult<MeetingMembershipDto>> LeaveAsync(Guid meetingId, Guid participantId, Guid operationId, CancellationToken cancellationToken = default);
}
