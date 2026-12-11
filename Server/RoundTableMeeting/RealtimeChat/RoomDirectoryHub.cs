using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Authentication;

namespace RoundTableMeeting.RealtimeChat;

/// <summary>维护房间目录订阅与在线状态。</summary>
/// <param name="presence">在线状态。</param>
/// <param name="bus">独立账号订阅的持久化进度。</param>
/// <param name="dispatcher">当前节点的页面投递连接。</param>
[Authorize]
public sealed class RoomDirectoryHub(HumanAccountPresence presence, IEventBus bus, AccountEventDispatcher dispatcher) : Hub
{
    /// <inheritdoc/>
    public override async Task OnConnectedAsync()
    {
        if (!Guid.TryParse(Context.User?.FindFirst(AuthenticationConstants.ClaimType)?.Value, out var userId))
        {
            Context.Abort();
            return;
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, AccountGroup(userId));
        await presence.ConnectAsync(userId, Context.ConnectionId);
        await base.OnConnectedAsync();
    }

    /// <inheritdoc/>
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        dispatcher.Detach(Context.ConnectionId);
        if (Guid.TryParse(Context.User?.FindFirst(AuthenticationConstants.ClaimType)?.Value, out var userId))
            await presence.DisconnectAsync(userId, Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    internal static string AccountGroup(Guid userId) => $"account/{userId:D}";

    /// <summary>登记当前网页，重连时接管原进度。</summary>
    /// <param name="subscriptionId">页面实例标识。</param>
    /// <param name="previousConnectionId">接管的原连接代次。</param>
    public async Task SubscribeAccount(Guid subscriptionId, string? previousConnectionId)
    {
        var page = Page(subscriptionId);
        if (!await bus.Accounts.RegisterAsync(page, previousConnectionId, Context.ConnectionAborted)) throw new HubException("invalid_subscription");
        dispatcher.Attach(page);
    }

    /// <summary>只确认当前登录账号在本页面、本代次实际领取的事件。</summary>
    /// <param name="subscriptionId">页面实例标识。</param>
    /// <param name="generation">收到通知的连接代次。</param>
    /// <param name="eventId">已应用通知的标识。</param>
    /// <returns>是否成功确认。</returns>
    public async Task<bool> AcknowledgeAccount(Guid subscriptionId, string generation, Guid eventId)
    {
        if (generation != Context.ConnectionId) return false;
        var page = Page(subscriptionId);
        var acknowledged = await bus.Accounts.AcknowledgeAsync(page, eventId, Context.ConnectionAborted);
        if (acknowledged) dispatcher.Wake(page.UserId);
        return acknowledged;
    }

    private AccountPageBinding Page(Guid id)
    {
        if (id == Guid.Empty || !Guid.TryParse(Context.User?.FindFirst(AuthenticationConstants.ClaimType)?.Value, out var userId))
            throw new HubException("invalid_subscription");
        return new(userId, id, Context.ConnectionId);
    }
}
