using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.RealtimeChat;

/// <summary>按登录页面的独立进度向当前传输连接交付账号事件。</summary>
/// <param name="scopes">按次创建授权和投递作用域。</param>
/// <param name="hub">账号通知的网页传输。</param>
/// <param name="logger">记录可重试的交付故障。</param>
public sealed class AccountEventDispatcher(IServiceScopeFactory scopes, IHubContext<MentionNotificationHub> hub,
    ILogger<AccountEventDispatcher> logger) : BackgroundService, IEventPublisher<MeetingRemoved>
{
    private readonly ConcurrentDictionary<string, AccountPageBinding> bindings = new();
    private readonly Dictionary<string, (Guid Id, long At)> lastSent = [];

    private readonly ConcurrentQueue<(AccountPageBinding Page, Guid Meeting)> removals = new();

    /// <inheritdoc/>
    public void Publish(MeetingRemoved fact)
    {
        foreach (var page in bindings.Values)
            if (fact.Accounts.Contains(page.UserId)) removals.Enqueue((page, fact.MeetingId));
    }

    internal void Attach(AccountPageBinding binding) => bindings[binding.ConnectionId] = binding;
    internal void Detach(string connection) => bindings.TryRemove(connection, out _);

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            while (removals.TryDequeue(out var notice))
            {
                if (bindings.GetValueOrDefault(notice.Page.ConnectionId) != notice.Page) continue;
                try { await hub.Clients.Client(notice.Page.ConnectionId).SendAsync("meetingRemoved", notice.Meeting, stoppingToken); }
                catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning("Online deletion notification failed ({ErrorType})", error.GetType().Name);
                }
            }
            foreach (var key in lastSent.Keys.Where(k => !bindings.ContainsKey(k)).ToArray()) lastSent.Remove(key);
            foreach (var page in bindings.Values)
            {
                try { await DeliverAsync(page, stoppingToken); }
                catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning("Account delivery will retry ({ErrorType})", error.GetType().Name);
                }
            }
        }
    }

    private async Task DeliverAsync(AccountPageBinding page, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var subscriptions = services.GetRequiredService<IEventBus>().Accounts;
        var item = await subscriptions.NextAsync(page, ct);
        if (item is null) return;
        var now = Environment.TickCount64;
        if (lastSent.TryGetValue(page.ConnectionId, out var last) && last.Id == item.EventId && now - last.At < 2000) return;
        using var lease = item.Availability is null
            ? await services.GetRequiredService<IMeetingRealtimeGate>().AcquireSharedAsync(item.MeetingId, ct) : null;
        if ((item.Availability is null && lease is null) || bindings.GetValueOrDefault(page.ConnectionId) != page) return;
        // 持有会议读租约后再次核验，避免移除、离会或删除与实际发送交错。
        if (!await subscriptions.CanSendAsync(page, item.EventId, ct)) return;
        object frame;
        if (item.Type == "UpdateMeetingInfo")
        {
            var meeting = await services.GetRequiredService<IMeetingRepository>().FindActiveByIdAsync(item.MeetingId, ct);
            if (meeting is null) return;
            frame = new { item.EventId, item.Type, item.MeetingId, meeting.Name, meeting.Description, item.IsReplay, deliveryGeneration = page.ConnectionId };
        }
        else if (item.Type == "RefreshAccountUnread")
            frame = new { item.EventId, item.Type, item.MeetingId, item.MessageId, item.VisibleSequence, item.IsReplay, deliveryGeneration = page.ConnectionId };
        else if (item.Type == "ShowHumanMention")
            frame = new { item.EventId, item.Type, item.MeetingId, item.MessageId, item.IsReplay, deliveryGeneration = page.ConnectionId };
        else
            frame = new { item.EventId, item.Type, item.MeetingId, item.Availability, item.IsReplay, deliveryGeneration = page.ConnectionId };
        await hub.Clients.Client(page.ConnectionId).SendAsync("accountEvent", frame, ct);
        lastSent[page.ConnectionId] = (item.EventId, now);
    }
}
