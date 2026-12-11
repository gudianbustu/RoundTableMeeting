using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.RealtimeChat;

/// <summary>按登录页面的独立进度向当前传输连接交付账号事件。</summary>
/// <param name="notifications">已提交的账号事件。</param>
/// <param name="scopes">按次创建授权和投递作用域。</param>
/// <param name="hub">账号通知的网页传输。</param>
/// <param name="logger">记录可重试的交付故障。</param>
public sealed class AccountEventDispatcher(IServiceScopeFactory scopes, IHubContext<RoomDirectoryHub> hub,
    ILogger<AccountEventDispatcher> logger, CommittedNotifications notifications) : BackgroundService, IEventPublisher<MeetingRemoved>
{
    private readonly ConcurrentDictionary<string, AccountPageBinding> bindings = new();
    private readonly Dictionary<string, (Guid Id, long At)> lastSent = [];

    private readonly ChangeSignal changed = new();
    private readonly ConcurrentDictionary<Guid, byte> dirty = new();
    private readonly Dictionary<string, long> retryAt = new();

    internal void Wake(Guid account)
    {
        dirty[account] = 0;
        changed.Notify();
    }

    private readonly ConcurrentQueue<(AccountPageBinding Page, Guid Meeting)> removals = new();

    /// <inheritdoc/>
    public void Publish(MeetingRemoved fact)
    {
        foreach (var page in bindings.Values)
            if (fact.Accounts.Contains(page.UserId)) removals.Enqueue((page, fact.MeetingId));
        changed.Notify();
    }

    internal void Attach(AccountPageBinding binding)
    {
        bindings[binding.ConnectionId] = binding;
        Wake(binding.UserId);
    }
    internal void Detach(string connection) { bindings.TryRemove(connection, out _); changed.Notify(); }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        notifications.AccountChanged += Wake;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var next = changed.Next;
                var accounts = dirty.Keys.Where(id => dirty.TryRemove(id, out _)).ToHashSet();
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
                foreach (var key in retryAt.Keys.Where(k => !bindings.ContainsKey(k)).ToArray()) retryAt.Remove(key);
                foreach (var page in bindings.Values)
                {
                    if (!accounts.Contains(page.UserId) && retryAt.GetValueOrDefault(page.ConnectionId, long.MaxValue) > Environment.TickCount64) continue;
                    retryAt.Remove(page.ConnectionId);
                    try { await DeliverAsync(page, stoppingToken); }
                    catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                    {
                        retryAt[page.ConnectionId] = Environment.TickCount64 + 250;
                        logger.LogWarning("Account delivery will retry ({ErrorType})", error.GetType().Name);
                    }
                }
                var due = retryAt.Values.DefaultIfEmpty(long.MaxValue).Min();
                if (due == long.MaxValue) await next.WaitAsync(stoppingToken);
                else try { await next.WaitAsync(TimeSpan.FromMilliseconds(Math.Max(0, due - Environment.TickCount64)), stoppingToken); }
                     catch (TimeoutException) { }
            }
        }
        finally { notifications.AccountChanged -= Wake; }
    }

    private async Task DeliverAsync(AccountPageBinding page, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var subscriptions = services.GetRequiredService<IEventBus>().Accounts;
        var item = await subscriptions.NextAsync(page, ct);
        if (item is null) return;
        var now = Environment.TickCount64;
        if (lastSent.TryGetValue(page.ConnectionId, out var last) && last.Id == item.EventId && now - last.At < 2000)
        { retryAt[page.ConnectionId] = last.At + 2000; return; }
        retryAt[page.ConnectionId] = now + 2000;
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
        else
            frame = new { item.EventId, item.Type, item.MeetingId, item.Availability, item.IsReplay, deliveryGeneration = page.ConnectionId };
        await hub.Clients.Client(page.ConnectionId).SendAsync("accountEvent", frame, ct);
        lastSent[page.ConnectionId] = (item.EventId, now);
    }
}
