using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>服务端接受退会请求时确认的目标和请求方。</summary>
/// <param name="Request">已授权的请求。</param>
/// <param name="Target">当前代次的目标会话。</param>
/// <param name="Requester">应接收待处理通知的网页身份。</param>
public sealed record AgentLeaveRequested(LeaveRequested Request, MeetingParticipant Target, MeetingParticipant Requester)
    : MeetingEvent(Request.MeetingId);
