using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.Authentication;

namespace RoundTableMeeting.RealtimeChat;

/// <summary>真人提及通知。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="MessageId">消息标识。</param>
public sealed record HumanMentionNotification(Guid MeetingId, Guid MessageId);
