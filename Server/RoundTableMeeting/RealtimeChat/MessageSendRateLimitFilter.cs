using Microsoft.AspNetCore.Mvc.Filters;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Errors;

namespace RoundTableMeeting.RealtimeChat;

/// <summary>消息消息发送频率限制配置过滤器。</summary>
/// <param name="limiter">频率限制器。</param>
/// <param name="currentUser">当前用户上下文。</param>
/// <param name="meetings">会议仓储。</param>
/// <param name="participants">会议中的参会身份及成员状态仓储。</param>
public sealed class MessageSendRateLimitFilter(
    MessageSendRateLimiter limiter,
    ICurrentUserContext currentUser,
    IMeetingRepository meetings,
    IMeetingParticipantRepository participants) : IAsyncResourceFilter
{
    /// <inheritdoc/>
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        if (!currentUser.IsAuthenticated
            || currentUser.UserId is not Guid userId
            || !Guid.TryParse(context.RouteData.Values["meetingId"]?.ToString(), out var meetingId))
        {
            await next();
            return;
        }

        var meeting = await meetings.FindActiveByIdAsync(meetingId, context.HttpContext.RequestAborted);
        var participant = meeting is null ? null : await participants.FindByUserAsync(meetingId, userId, context.HttpContext.RequestAborted);
        if (meeting is null || participant is null)
        {
            await next();
            return;
        }

        var source = context.HttpContext.Connection.RemoteIpAddress?.ToString();
        if (limiter.TryAcquire(userId, participant.ID, source, out var retryAfterSeconds))
        {
            await next();
            return;
        }

        context.HttpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        context.Result = ApiProblemDetailsWriter.CreateResult(context.HttpContext, StatusCodes.Status429TooManyRequests, "message_send_rate_limited");
    }
}
