using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Application.RealtimeChat;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.RealtimeChat;

/// <summary>将持久化投递推给当前连接，直到网页确认或以新连接接管。</summary>
/// <param name="scopes">每次交付使用独立的授权读取作用域。</param>
/// <param name="hub">当前节点的网页传输。</param>
/// <param name="log">投递失败记录。</param>
public sealed class WebEventDispatcher(IServiceScopeFactory scopes, IHubContext<MeetingChatHub> hub,
    ILogger<WebEventDispatcher> log) : BackgroundService
{
    private readonly ConcurrentDictionary<string, WebEventBinding> bindings = new();
    private readonly Dictionary<string, (Guid EventId, long SentAt)> lastSent = [];

    internal void Attach(WebEventBinding binding) => bindings[binding.ConnectionId] = binding;
    internal void Detach(string connectionId) => bindings.TryRemove(connectionId, out _);
    internal WebEventBinding? Find(string connectionId) => bindings.GetValueOrDefault(connectionId);

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var id in lastSent.Keys.Where(id => !bindings.ContainsKey(id)).ToArray()) lastSent.Remove(id);
            foreach (var binding in bindings.Values)
            {
                try { await DeliverAsync(binding, stoppingToken); }
                catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                {
                    log.LogWarning("Web event delivery will retry for meeting {MeetingId} ({ErrorType})", binding.MeetingId, error.GetType().Name);
                }
            }
        }
    }

    private async Task DeliverAsync(WebEventBinding binding, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var lease = await services.GetRequiredService<IMeetingRealtimeGate>().AcquireSharedAsync(binding.MeetingId, ct);
        if (lease is null || Find(binding.ConnectionId) != binding) return;
        var bus = services.GetRequiredService<IEventBus>();
        var item = await bus.Web.NextAsync(binding, ct);
        if (item is null) return;
        var now = Environment.TickCount64;
        if (lastSent.TryGetValue(binding.ConnectionId, out var previous) && previous.EventId == item.EventId
            && now - previous.SentAt < 2000) return;
        if (await services.GetRequiredService<IMeetingRepository>().FindActiveByIdAsync(binding.MeetingId, ct) is null) return;
        object frame;
        if (item.Type == "UpdateParticipant")
        {
            frame = new { item.EventId, binding.MeetingId, item.Type, deliveryGeneration = binding.ConnectionId,
                payload = new { participantId = item.SubjectId } };
        }
        else
        {
            var row = await services.GetRequiredService<IMessageVisibilityRepository>()
                .FindAsync(binding.MeetingId, binding.ReceiverId, item.SubjectId, ct: ct);
            if (row is null)
            {
                // 已失去读取资格的引用不能堵住后续合法投递。
                await bus.Web.AcknowledgeAsync(binding, item.EventId, ct);
                return;
            }
            var payload = await services.GetRequiredService<VisibleMessageMapper>().MapAsync(row, ct);
            frame = new { item.EventId, binding.MeetingId, item.Type, visibleSequence = payload.Sequence,
                deliveryGeneration = binding.ConnectionId, payload };
        }
        await hub.Clients.Client(binding.ConnectionId).SendAsync("meetingEvent", frame, ct);
        lastSent[binding.ConnectionId] = (item.EventId, now);
    }
}
