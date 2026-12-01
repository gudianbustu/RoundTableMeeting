using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.Authentication;

namespace RoundTableMeeting.RealtimeChat;

/// <summary>提及通知实时通信中心。</summary>
/// <param name="presence">在线状态。</param>
[Authorize]
public sealed class MentionNotificationHub(HumanAccountPresence presence) : Hub
{
    /// <inheritdoc/>
    public override async Task OnConnectedAsync()
    {
        if (!Guid.TryParse(Context.User?.FindFirst(AuthenticationConstants.ClaimType)?.Value, out var userId))
        {
            Context.Abort();
            return;
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, AccountGroup(userId), Context.ConnectionAborted);
        await presence.ConnectAsync(userId, Context.ConnectionId);
        await base.OnConnectedAsync();
    }

    /// <inheritdoc/>
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (Guid.TryParse(Context.User?.FindFirst(AuthenticationConstants.ClaimType)?.Value, out var userId))
            await presence.DisconnectAsync(userId, Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>订阅会议活动通知。</summary>
    public Task SubscribeMeetingActivity()
    {
        if (!Guid.TryParse(Context.User?.FindFirst(AuthenticationConstants.ClaimType)?.Value, out var userId))
            throw new HubException("unauthenticated");
        return Groups.AddToGroupAsync(Context.ConnectionId, ActivityGroup(userId), Context.ConnectionAborted);
    }

    internal static string ActivityGroup(Guid userId) => $"meeting-activity:{userId:N}";
    internal static string AccountGroup(Guid userId) => $"human-mentions:{userId:N}";
}
