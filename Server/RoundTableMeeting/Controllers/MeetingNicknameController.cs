using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RoundTableMeeting.Abstraction.Enums;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Authentication;
using RoundTableMeeting.Errors;
using RoundTableMeeting.Meetings;

namespace RoundTableMeeting.Controllers;

/// <summary>提供会议昵称相关的 HTTP 接口。</summary>
/// <param name="currentUser">当前用户上下文。</param>
/// <param name="gate">会议实时并发访问控制。</param>
/// <param name="names">名称列表。</param>
[ApiController, Authorize, NoStoreResponse]
public sealed class MeetingNicknameController(ICurrentUserContext currentUser, IMeetingRealtimeGate gate, MeetingNicknameService names) : ControllerBase
{
    /// <summary>修改显示名称。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="request">重命名会议中的参会身份及成员状态请求。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含修改显示名称结果的 HTTP 响应。</returns>
    [RequireBrowserOrigin(true)]
    [HttpPut("api/meetings/{meetingId:guid}/participants/me/display-name")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Rename(Guid meetingId, RenameMeetingParticipantRequest request, CancellationToken ct)
    {
        if (currentUser.UserId is not Guid id) return Unauthorized();
        using var lease = await gate.AcquireSharedAsync(meetingId, ct);
        if (lease is null) return ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found");
        return await names.RenameHumanAsync(meetingId, id, request.DisplayName, ct) switch
        {
            MeetingOperationStatus.Success => NoContent(),
            MeetingOperationStatus.ValidationFailed => ApiProblemDetailsWriter.CreateResult(HttpContext, 400, "validation_failed"),
            MeetingOperationStatus.DisplayNameTaken => ApiProblemDetailsWriter.CreateResult(HttpContext, 409, "display_name_taken"),
            _ => ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found")
        };
    }
}
