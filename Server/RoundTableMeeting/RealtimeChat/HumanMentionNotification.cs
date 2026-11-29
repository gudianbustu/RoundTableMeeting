using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.Authentication;

namespace RoundTableMeeting.RealtimeChat;

public sealed record HumanMentionNotification(Guid MeetingId, Guid MessageId);
