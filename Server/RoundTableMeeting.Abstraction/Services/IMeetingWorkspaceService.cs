using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Abstraction.Contracts.Meetings;
using RoundTableMeeting.Abstraction.Enums;
namespace RoundTableMeeting.Abstraction.Services;
/// <summary>为当前用户提供工作台的会议查询、创建、加入、管理与删除操作。</summary>
public interface IMeetingWorkspaceService
{
    /// <summary>由在会的邀请人或创建者发起操作。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">受管理的 Agent。</param>
    /// <param name="action">期望的模式或退会操作。</param>
    /// <param name="ct">请求取消令牌。</param>
    /// <returns>请求是否已被接受。</returns>
    Task<MeetingOperationResult<ParticipationDelivery>> RequestAgentActionAsync(Guid meetingId, Guid participantId, string action, CancellationToken ct);
    /// <summary>根据创建请求建立会议并登记创建者的参会身份。</summary>
    /// <param name="request">创建会议请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态以及创建成功或重复提交时对应的会议结果。</returns>
    Task<MeetingOperationResult<CreateMeetingResultDto>> CreateAsync(CreateMeetingRequest request, CancellationToken cancellationToken = default);
    /// <summary>更新会议名称和说明。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="request">更新会议信息请求。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>操作状态。</returns>
    Task<MeetingOperationResult<object>> UpdateInformationAsync(Guid meetingId, UpdateMeetingInformationRequest request, CancellationToken ct);
    /// <summary>切换会议的讨论模式。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="mode">模式。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>操作状态。</returns>
    Task<MeetingOperationResult<object>> SetDiscussionModeAsync(Guid meetingId, string mode, CancellationToken ct);
    /// <summary>列出当前用户的会议，可选择历史会议列表。</summary>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <param name="history">是否查询历史会议。</param>
    /// <returns>与当前用户相关的会议摘要列表。</returns>
    Task<IReadOnlyList<MeetingListItemDto>> ListAsync(CancellationToken cancellationToken = default, bool history = false);
    /// <summary>保存当前账号的相对会议顺序。</summary>
    /// <param name="meetingId">要移动的会议。</param>
    /// <param name="targetId">参照会议。</param>
    /// <param name="after">是否排在参照会议之后。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>移动会议的操作结果。</returns>
    Task<bool> MoveMeetingAsync(Guid meetingId, Guid targetId, bool after, CancellationToken ct);
    /// <summary>获取当前用户有权访问的会议详情。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态以及成功时的会议详情。</returns>
    Task<MeetingOperationResult<MeetingDetailsDto>> GetAsync(Guid meetingId, CancellationToken cancellationToken = default);
    /// <summary>读取目标会议的邀请信息。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及获准访问时的会议邀请。</returns>
    Task<MeetingOperationResult<MeetingInvitationDto>> InvitationAsync(Guid meetingId, CancellationToken cancellationToken = default);
    /// <summary>根据入会信息预览会议和当前用户的加入状态。</summary>
    /// <param name="request">预览加入请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的加入预览。</returns>
    Task<MeetingOperationResult<JoinPreviewDto>> PreviewJoinAsync(PreviewJoinRequest request, CancellationToken cancellationToken = default);
    /// <summary>将参会身份加入会议。</summary>
    /// <param name="request">加入会议请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的会议详情。</returns>
    Task<MeetingOperationResult<MeetingDetailsDto>> JoinAsync(JoinMeetingRequest request, CancellationToken cancellationToken = default);
    /// <summary>将历史会议从列表隐藏，或请求重新加入。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="rejoin">是否重新加入会议。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>历史列表操作的处理状态。</returns>
    Task<MeetingOperationStatus> UpdateHistoryAsync(Guid meetingId, bool rejoin, CancellationToken ct);
    /// <summary>校验删除确认信息并请求删除会议。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="confirmationName">用于确认删除的会议名称。</param>
    /// <param name="operationId">用于识别重复操作的标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>删除操作的受理或拒绝状态。</returns>
    Task<MeetingOperationResult<object>> DeleteAsync(Guid meetingId, string confirmationName, Guid operationId, CancellationToken cancellationToken = default);
    /// <summary>处理当前参会者提交的离会请求。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="request">离开会议请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态和本次离会后的成员状态。</returns>
    Task<MeetingOperationResult<MeetingMembershipDto>> LeaveAsync(Guid meetingId, LeaveMeetingRequest request, CancellationToken cancellationToken = default);
    /// <summary>读取指定会议删除操作的处理进度。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="operationId">用于识别重复操作的标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及可查询到的删除进度。</returns>
    Task<MeetingOperationResult<MeetingDeletionStatusDto>> DeletionStatusAsync(Guid meetingId, Guid operationId, CancellationToken cancellationToken = default);
}
