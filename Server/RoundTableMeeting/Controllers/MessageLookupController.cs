using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Errors;
using RoundTableMeeting.Authentication;
namespace RoundTableMeeting.Controllers;

/// <summary>提供消息查询相关的 HTTP 接口。</summary>
/// <param name="lookup">消息查询服务。</param>
[ApiController, Authorize, NoStoreResponse]
[ProducesResponseType(typeof(ApiProblemDetails), 400)]
[ProducesResponseType(typeof(ApiProblemDetails), 401)]
[ProducesResponseType(typeof(ApiProblemDetails), 404)]
[ProducesResponseType(typeof(ApiProblemDetails), 409)]
[ProducesResponseType(typeof(ApiProblemDetails), 410)]
[ProducesResponseType(typeof(ApiProblemDetails), 413)]
[ProducesResponseType(typeof(ApiProblemDetails), 503)]
[Route("api/meetings/{meetingId:guid}")]
public sealed class MessageLookupController(IMessageLookupService lookup) : ControllerBase
{
    /// <summary>按消息标识读取当前参会者可见的消息。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="messageId">消息标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含按消息标识读取当前参会者可见的消息结果的 HTTP 响应。</returns>
    [HttpGet("messages/{messageId:guid}")]
    [ProducesResponseType(typeof(MessageDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMessage(Guid meetingId, Guid messageId, CancellationToken ct)
        => Result(await lookup.GetMessageAsync(meetingId, messageId, ct));
    /// <summary>查询客户端提交标识对应的消息提交状态。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="submissionId">提交标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含查询客户端提交标识对应的消息提交状态结果的 HTTP 响应。</returns>
    [HttpGet("submissions/{submissionId:guid}")]
    [ProducesResponseType(typeof(SubmissionStatusDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSubmission(Guid meetingId, Guid submissionId, CancellationToken ct)
        => Result(await lookup.GetSubmissionAsync(meetingId, submissionId, ct));
    private IActionResult Result<T>(MessageOperationResult<T> result) => result.Status switch
    {
        MessageOperationStatus.Success => Ok(result.Data),
        MessageOperationStatus.Unauthenticated => ApiProblemDetailsWriter.CreateResult(HttpContext, 401, "unauthenticated"),
        MessageOperationStatus.MeetingDeleting => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "meeting_deleting"),
        MessageOperationStatus.MeetingDeleted => ApiProblemDetailsWriter.CreateResult(HttpContext, 410, "meeting_deleted"),
        MessageOperationStatus.MessageNotFound => ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "message_not_found"),
        _ => ApiProblemDetailsWriter.CreateResult(HttpContext, 404, "meeting_not_found")
    };
}
