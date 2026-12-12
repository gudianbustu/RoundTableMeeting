using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>服务端接受退会请求时确认的目标和请求方。</summary>
/// <param name="Request">已授权的请求。</param>
/// <param name="Target">当前代次的目标会话。</param>
public sealed record AgentLeaveRequested(LeaveRequested Request, MeetingParticipant Target)
    : MeetingEvent(Request.MeetingId);
