using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.RealtimeChat;
using Microsoft.AspNetCore.Mvc;
using RoundTableMeeting.Abstraction.Contracts.Meetings;
using RoundTableMeeting.Abstraction.Enums;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Authentication;
using RoundTableMeeting.Errors;
using RoundTableMeeting.Meetings;

namespace RoundTableMeeting.Controllers;

/// <summary>提供会议列表相关的 HTTP 接口。</summary>
/// <param name="service">会议工作台服务。</param>
[ApiController]
[Route("api/meetings")]
[Authorize]
[NoStoreResponse]
public sealed class MeetingsController(IMeetingWorkspaceService service) : ControllerBase
{
    /// <summary>更新会议名称和说明。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="request">更新会议信息请求。</param>
    /// <param name="hub">用于向订阅者发送实时事件的通信上下文。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含更新会议名称和说明结果的 HTTP 响应。</returns>
    [HttpPut("{meetingId:guid}/information")]
    [RequireBrowserOrigin(true)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UpdateInformation(Guid meetingId, UpdateMeetingInformationRequest request,
        [FromServices] IHubContext<MeetingChatHub> hub, CancellationToken ct)
    {
        var result = await service.UpdateInformationAsync(meetingId, request, ct);
        if (result.Status == MeetingOperationStatus.Success)
        {
            await hub.Clients.Group(MeetingChatHub.Group(meetingId)).SendAsync("meetingInformationChanged", cancellationToken: ct);
            return NoContent();
        }
        return result.Status switch
        {
            MeetingOperationStatus.CreatorRequired => ApiProblemDetailsWriter.CreateResult(HttpContext, 403, "meeting_creator_required"),
            MeetingOperationStatus.ValidationFailed => ApiProblemDetailsWriter.CreateResult(HttpContext, 400, "validation_failed"),
            MeetingOperationStatus.DeleteBusy => ApiProblemDetailsWriter.CreateResult(HttpContext, 409, "meeting_busy"),
            MeetingOperationStatus.Unauthenticated => ApiProblemDetailsWriter.CreateResult(HttpContext, 401, "unauthenticated"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found")
        };
    }

    /// <summary>切换会议的讨论模式。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="request">设置讨论模式请求。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含切换会议的讨论模式结果的 HTTP 响应。</returns>
    [HttpPut("{meetingId:guid}/discussion-mode")]
    [RequireBrowserOrigin(true)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetDiscussionMode(Guid meetingId, SetDiscussionModeRequest request, CancellationToken ct)
    {
        var result = await service.SetDiscussionModeAsync(meetingId, request.Mode, ct);
        return result.Status switch
        {
            MeetingOperationStatus.Success => NoContent(),
            MeetingOperationStatus.CreatorRequired => ApiProblemDetailsWriter.CreateResult(HttpContext, 403, "meeting_creator_required"),
            MeetingOperationStatus.ValidationFailed => ApiProblemDetailsWriter.CreateResult(HttpContext, 400, "validation_failed", result.Errors),
            MeetingOperationStatus.DeleteBusy => ApiProblemDetailsWriter.CreateResult(HttpContext, 409, "meeting_busy"),
            MeetingOperationStatus.Unauthenticated => ApiProblemDetailsWriter.CreateResult(HttpContext, 401, "unauthenticated"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found")
        };
    }

    /// <summary>列出可访问的条目。</summary>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <param name="view">可见记录。</param>
    /// <returns>包含列出可访问的条目结果的 HTTP 响应。</returns>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<MeetingListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> List(CancellationToken cancellationToken, [FromQuery] string view = "active")
    {
        if (view is not ("active" or "history")) return ApiProblemDetailsWriter.CreateResult(HttpContext, 400, "validation_failed",
            new Dictionary<string, string[]> { ["view"] = ["Use active or history."] });
        return Ok(await service.ListAsync(cancellationToken, view == "history"));
    }

    /// <summary>创建记录。</summary>
    /// <param name="request">创建会议请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含创建记录结果的 HTTP 响应。</returns>
    [HttpPost]
    [RequireBrowserOrigin(true)]
    [ProducesResponseType(typeof(CreateMeetingResultDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(CreateMeetingResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status415UnsupportedMediaType, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status410Gone, "application/problem+json")]
    public async Task<IActionResult> Create(CreateMeetingRequest request, CancellationToken cancellationToken)
    {
        var result = await service.CreateAsync(request, cancellationToken);
        return result.Status switch
        {
            MeetingOperationStatus.Created => CreatedAtAction(nameof(Get), new { meetingId = result.Data!.Meeting.MeetingId }, result.Data),
            MeetingOperationStatus.Replayed => Ok(result.Data),
            MeetingOperationStatus.ValidationFailed => ApiProblemDetailsWriter.CreateResult(HttpContext, 400, "validation_failed", result.Errors),
            MeetingOperationStatus.CreationRequestMismatch => ApiProblemDetailsWriter.CreateResult(HttpContext, 409, "creation_request_mismatch"),
            MeetingOperationStatus.CreationRequestConsumed => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "creation_request_consumed"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, 500, "internal_error")
        };
    }

    /// <summary>获取当前用户可见的会议详情。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含获取当前用户可见的会议详情结果的 HTTP 响应。</returns>
    [HttpGet("{meetingId:guid}")]
    [ProducesResponseType(typeof(MeetingDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status410Gone, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> Get(Guid meetingId, CancellationToken cancellationToken)
    {
        var result = await service.GetAsync(meetingId, cancellationToken);
        return result.Status switch
        {
            MeetingOperationStatus.Success => Ok(result.Data),
            MeetingOperationStatus.Unauthenticated => ApiProblemDetailsWriter.CreateResult(HttpContext, 401, "unauthenticated"),
            MeetingOperationStatus.MeetingDeleting => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "meeting_deleting"),
            MeetingOperationStatus.MeetingDeleted => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "meeting_deleted"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found")
        };
    }

    /// <summary>获取加入该会议所需的邀请信息。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含获取加入该会议所需的邀请信息结果的 HTTP 响应。</returns>
    [HttpPost("{meetingId:guid}/invitation")]
    [RequireBrowserOrigin(false)]
    [ProducesResponseType(typeof(MeetingInvitationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status410Gone, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> Invitation(Guid meetingId, CancellationToken cancellationToken)
    {
        var result = await service.InvitationAsync(meetingId, cancellationToken);
        return result.Status switch
        {
            MeetingOperationStatus.Success => Ok(result.Data),
            MeetingOperationStatus.MembershipLeft => ApiProblemDetailsWriter.CreateResult(HttpContext, 409, "membership_left"),
            MeetingOperationStatus.MeetingDeleting => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "meeting_deleting"),
            MeetingOperationStatus.MeetingDeleted => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "meeting_deleted"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found")
        };
    }

    /// <summary>预览本次加入会议的结果。</summary>
    /// <param name="request">预览加入请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含预览本次加入会议的结果结果的 HTTP 响应。</returns>
    [HttpPost("join/preview")]
    [RequireBrowserOrigin(true)]
    [ServiceFilter(typeof(MeetingJoinRateLimitFilter))]
    [ProducesResponseType(typeof(JoinPreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status410Gone, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status415UnsupportedMediaType, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> Preview(PreviewJoinRequest request, CancellationToken cancellationToken)
    {
        var result = await service.PreviewJoinAsync(request, cancellationToken);
        return result.Status switch
        {
            MeetingOperationStatus.Success => Ok(result.Data),
            MeetingOperationStatus.ValidationFailed => ApiProblemDetailsWriter.CreateResult(HttpContext, 400, "validation_failed", result.Errors),
            MeetingOperationStatus.MeetingDeleting => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "meeting_deleting"),
            MeetingOperationStatus.MeetingDeleted => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "meeting_deleted"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found")
        };
    }

    /// <summary>将参会身份加入会议。</summary>
    /// <param name="request">加入会议请求。</param>
    /// <param name="hub">用于向订阅者发送实时事件的通信上下文。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含将参会身份加入会议结果的 HTTP 响应。</returns>
    [HttpPost("join")]
    [RequireBrowserOrigin(true)]
    [ServiceFilter(typeof(MeetingJoinRateLimitFilter))]
    [ProducesResponseType(typeof(MeetingDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status410Gone, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status415UnsupportedMediaType, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> Join(JoinMeetingRequest request, [FromServices] IHubContext<MeetingChatHub> hub, CancellationToken cancellationToken)
    {
        var result = await service.JoinAsync(request, cancellationToken);
        if (result.Status == MeetingOperationStatus.Success && result.Data is not null)
            await hub.Clients.Group(MeetingChatHub.Group(result.Data.MeetingId)).SendAsync("membershipChanged", cancellationToken);
        return result.Status switch
        {
            MeetingOperationStatus.Success => Ok(result.Data),
            MeetingOperationStatus.AlreadyMember => Ok(result.Data),
            MeetingOperationStatus.DisplayNameTaken => ApiProblemDetailsWriter.CreateResult(HttpContext, 409, "display_name_taken"),
            MeetingOperationStatus.JoinConflict => ApiProblemDetailsWriter.CreateResult(HttpContext, 409, "meeting_join_conflict"),
            MeetingOperationStatus.ValidationFailed => ApiProblemDetailsWriter.CreateResult(HttpContext, 400, "validation_failed", result.Errors),
            MeetingOperationStatus.MeetingDeleting => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "meeting_deleting"),
            MeetingOperationStatus.MeetingDeleted => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "meeting_deleted"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found")
        };
    }

    /// <summary>移除指定记录或资源。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="request">删除会议请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含移除指定记录或资源结果的 HTTP 响应。</returns>
    [HttpPost("{meetingId:guid}/deletion")]
    [RequireBrowserOrigin(true)]
    [ProducesResponseType(typeof(MeetingDeletionStatusDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status410Gone, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status415UnsupportedMediaType, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> Delete(Guid meetingId, DeleteMeetingRequest request, CancellationToken cancellationToken)
    {
        var result = await service.DeleteAsync(meetingId, request.ConfirmationName, request.OperationId, cancellationToken);
        return result.Status switch
        {
            MeetingOperationStatus.Accepted => Accepted(result.Data),
            MeetingOperationStatus.Success => NoContent(),
            MeetingOperationStatus.DeleteBusy => ApiProblemDetailsWriter.CreateResult(HttpContext, 409, "meeting_delete_busy"),
            MeetingOperationStatus.CreatorRequired => ApiProblemDetailsWriter.CreateResult(HttpContext, 403, "meeting_creator_required"),
            MeetingOperationStatus.ValidationFailed => ApiProblemDetailsWriter.CreateResult(HttpContext, 400, "validation_failed", result.Errors),
            MeetingOperationStatus.MeetingDeleting => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "meeting_deleting"),
            MeetingOperationStatus.MeetingDeleted => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "meeting_deleted"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found")
        };
    }
    /// <summary>恢复参会者的会议成员身份。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="hub">用于向订阅者发送实时事件的通信上下文。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含恢复参会者的会议成员身份结果的 HTTP 响应。</returns>
    [HttpPost("{meetingId:guid}/rejoin")]
    [RequireBrowserOrigin(false)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Rejoin(Guid meetingId, [FromServices] IHubContext<MeetingChatHub> hub, CancellationToken ct)
    {
        var result = await UpdateHistory(meetingId, true, ct);
        if (result is NoContentResult) await hub.Clients.Group(MeetingChatHub.Group(meetingId)).SendAsync("membershipChanged", ct);
        return result;
    }

    /// <summary>从用户的历史会议列表中隐藏会议。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含从用户的历史会议列表中隐藏会议结果的 HTTP 响应。</returns>
    [HttpDelete("{meetingId:guid}/history")]
    [RequireBrowserOrigin(false)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> HideFromHistory(Guid meetingId, CancellationToken ct) => UpdateHistory(meetingId, false, ct);

    private async Task<IActionResult> UpdateHistory(Guid meetingId, bool rejoin, CancellationToken ct)
        => await service.UpdateHistoryAsync(meetingId, rejoin, ct) switch
        {
            MeetingOperationStatus.Success => NoContent(),
            MeetingOperationStatus.AlreadyMember => ApiProblemDetailsWriter.CreateResult(HttpContext, 409, "already_member"),
            MeetingOperationStatus.Unauthenticated => ApiProblemDetailsWriter.CreateResult(HttpContext, 401, "unauthenticated"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found")
        };

    /// <summary>从会议移除指定参会者。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="request">离开会议请求。</param>
    /// <param name="currentUser">当前用户。</param>
    /// <param name="membership">成员关系。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含从会议移除指定参会者结果的 HTTP 响应。</returns>
    [HttpPost("{meetingId:guid}/participants/{participantId:guid}/remove")]
    [RequireBrowserOrigin(true)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemoveParticipant(Guid meetingId, Guid participantId, LeaveMeetingRequest request,
        [FromServices] ICurrentUserContext currentUser, [FromServices] IMeetingMembershipService membership, CancellationToken ct)
    {
        if (currentUser.UserId is not Guid userId) return Unauthorized();
        var result = await membership.RemoveAsync(meetingId, userId, participantId, request.OperationId, ct);
        return result.Status switch
        {
            MeetingOperationStatus.Success => NoContent(),
            MeetingOperationStatus.CreatorRequired => ApiProblemDetailsWriter.CreateResult(HttpContext, 403, "meeting_creator_required"),
            MeetingOperationStatus.CreatorCannotLeave => ApiProblemDetailsWriter.CreateResult(HttpContext, 409, "creator_cannot_leave"),
            MeetingOperationStatus.ValidationFailed => ApiProblemDetailsWriter.CreateResult(HttpContext, 400, "validation_failed"),
            MeetingOperationStatus.DeleteBusy => ApiProblemDetailsWriter.CreateResult(HttpContext, 409, "meeting_busy"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found")
        };
    }

    /// <summary>让当前参会者退出会议。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="request">离开会议请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含让当前参会者退出会议结果的 HTTP 响应。</returns>
    [HttpPost("{meetingId:guid}/leave")]
    [RequireBrowserOrigin(true)]
    [ProducesResponseType(typeof(MeetingMembershipDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status410Gone, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Leave(Guid meetingId, LeaveMeetingRequest request, CancellationToken cancellationToken)
    {
        var result = await service.LeaveAsync(meetingId, request, cancellationToken);
        return result.Status switch
        {
            MeetingOperationStatus.Success => Ok(result.Data),
            MeetingOperationStatus.Unauthenticated => ApiProblemDetailsWriter.CreateResult(HttpContext, 401, "unauthenticated"),
            MeetingOperationStatus.CreatorCannotLeave => ApiProblemDetailsWriter.CreateResult(HttpContext, 409, "creator_cannot_leave"),
            MeetingOperationStatus.DeleteBusy => ApiProblemDetailsWriter.CreateResult(HttpContext, 409, "meeting_busy"),
            MeetingOperationStatus.ValidationFailed => ApiProblemDetailsWriter.CreateResult(HttpContext, 400, "validation_failed", result.Errors),
            MeetingOperationStatus.MeetingDeleting => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "meeting_deleting"),
            MeetingOperationStatus.MeetingDeleted => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "meeting_deleted"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found")
        };
    }

    /// <summary>查询指定删除操作的处理进度。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="operationId">用于识别重复操作的标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>包含查询指定删除操作的处理进度结果的 HTTP 响应。</returns>
    [HttpGet("{meetingId:guid}/deletion/{operationId:guid}")]
    [ProducesResponseType(typeof(MeetingDeletionStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeletionStatus(Guid meetingId, Guid operationId, CancellationToken cancellationToken)
    {
        var result = await service.DeletionStatusAsync(meetingId, operationId, cancellationToken);
        return result.Status == MeetingOperationStatus.Success ? Ok(result.Data) : ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found");
    }
}
