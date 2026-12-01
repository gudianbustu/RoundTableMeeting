using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Application.RealtimeChat;

namespace RoundTableMeeting.RealtimeChat;

/// <summary>会议在线状态登记表。</summary>
/// <param name="options">实时聊天配置项。</param>
/// <param name="hub">用于向订阅者发送实时事件的通信上下文。</param>
/// <param name="timeProvider">提供当前时间的时钟。</param>
public sealed class MeetingPresenceRegistry(RealtimeChatOptions options, IHubContext<MeetingChatHub> hub, TimeProvider timeProvider)
{
    private readonly ConcurrentDictionary<string, ConnectionBinding> connections = new();
    private readonly Dictionary<(Guid MeetingId, Guid ParticipantId), CancellationTokenSource> pendingOffline = new();
    private readonly object sync = new();

    /// <summary>将实时连接登记到会议中的参会者名下。</summary>
    /// <param name="connectionId">连接标识。</param>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="abort">用于终止操作的回调。</param>
    /// <returns>成功完成将实时连接登记到会议中的参会者名下时为 true。</returns>
    public bool Register(string connectionId, Guid meetingId, Guid participantId, Action abort)
    {
        lock (sync)
        {
            var key = (meetingId, participantId);
            var cancelled = pendingOffline.Remove(key, out var pending);
            pending?.Cancel();
            pending?.Dispose();
            connections[connectionId] = new(meetingId, participantId, abort);
            return !cancelled && connections.Values.Count(value => value.MeetingId == meetingId && value.ParticipantId == participantId) == 1;
        }
    }

    /// <summary>立即撤销指定连接的在线登记。</summary>
    /// <param name="connectionId">连接标识。</param>
    /// <returns>本次操作返回的组合数据；没有匹配结果时为 null。</returns>
    public ((Guid MeetingId, Guid ParticipantId) Binding, bool BecameOffline)? UnregisterImmediately(string connectionId)
    {
        lock (sync)
        {
            if (!connections.TryRemove(connectionId, out var binding)) return null;
            var identity = (binding.MeetingId, binding.ParticipantId);
            return (identity, !connections.Values.Any(value => value.MeetingId == identity.MeetingId && value.ParticipantId == identity.ParticipantId));
        }
    }

    /// <summary>安排在断线宽限期后发布离线状态。</summary>
    /// <param name="connectionId">连接标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>成功完成安排在断线宽限期后发布离线状态时为 true。</returns>
    public bool ScheduleOffline(string connectionId, CancellationToken cancellationToken = default)
    {
        (Guid MeetingId, Guid ParticipantId) binding;
        CancellationTokenSource delaySource;
        lock (sync)
        {
            if (!connections.TryRemove(connectionId, out var removed)) return false;
            binding = (removed.MeetingId, removed.ParticipantId);
            if (connections.Values.Any(value => value.MeetingId == binding.MeetingId && value.ParticipantId == binding.ParticipantId)) return false;
            if (pendingOffline.Remove(binding, out var previous))
            {
                previous.Cancel();
                previous.Dispose();
            }
            delaySource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            pendingOffline[binding] = delaySource;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(options.PresenceDisconnectGraceSeconds), delaySource.Token);
                lock (sync)
                {
                    if (connections.Values.Any(value => value.MeetingId == binding.MeetingId && value.ParticipantId == binding.ParticipantId)) return;
                }
                await hub.Clients.Group(MeetingChatHub.Group(binding.MeetingId)).SendAsync("participantPresenceChanged", new ParticipantPresenceDto(binding.ParticipantId, "offline", timeProvider.GetUtcNow()), delaySource.Token);
            }
            catch (OperationCanceledException) { }
            finally
            {
                lock (sync)
                {
                    if (pendingOffline.TryGetValue(binding, out var current) && ReferenceEquals(current, delaySource)) pendingOffline.Remove(binding);
                }
                delaySource.Dispose();
            }
        }, CancellationToken.None);
        return true;
    }

    /// <summary>获取会议中当前在线的参会者。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <returns>标识列表。</returns>
    public IReadOnlyList<Guid> GetOnline(Guid meetingId)
    {
        lock (sync)
            return connections.Values.Where(value => value.MeetingId == meetingId).Select(value => value.ParticipantId)
                .Concat(pendingOffline.Keys.Where(key => key.MeetingId == meetingId).Select(key => key.ParticipantId))
                .Distinct().ToArray();
    }

    /// <summary>读取请求指定的数据。</summary>
    /// <param name="connectionId">连接标识。</param>
    /// <returns>本次操作返回的组合数据；没有匹配结果时为 null。</returns>
    public (Guid MeetingId, Guid ParticipantId)? Get(string connectionId) => connections.TryGetValue(connectionId, out var value) ? (value.MeetingId, value.ParticipantId) : null;

    /// <summary>清除该会议的登记数据。</summary>
    /// <param name="meetingId">会议标识。</param>
    public void RemoveMeeting(Guid meetingId)
    {
        lock (sync)
        {
            foreach (var pair in connections.Where(pair => pair.Value.MeetingId == meetingId).ToArray()) connections.TryRemove(pair.Key, out _);
            foreach (var pair in pendingOffline.Where(pair => pair.Key.MeetingId == meetingId).ToArray())
            {
                pendingOffline.Remove(pair.Key);
                pair.Value.Cancel();
                pair.Value.Dispose();
            }
        }
    }

    /// <summary>读取已登记的实时连接。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantIds">参会者标识列表。</param>
    /// <returns>文本列表。</returns>
    public IReadOnlyList<string> GetConnections(Guid meetingId, IReadOnlySet<Guid> participantIds)
        => connections.Where(pair => pair.Value.MeetingId == meetingId && participantIds.Contains(pair.Value.ParticipantId)).Select(pair => pair.Key).ToArray();

    /// <summary>中止该参会者的在途操作。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    public void AbortParticipant(Guid meetingId, Guid participantId)
    {
        ConnectionBinding[] bindings;
        lock (sync)
        {
            var matches = connections.Where(pair => pair.Value.MeetingId == meetingId && pair.Value.ParticipantId == participantId).ToArray();
            bindings = matches.Select(pair => pair.Value).ToArray();
            foreach (var pair in matches) connections.TryRemove(pair.Key, out _);
            if (pendingOffline.Remove((meetingId, participantId), out var pending)) { pending.Cancel(); pending.Dispose(); }
        }
        foreach (var binding in bindings) binding.Abort();
    }

    /// <summary>中止会议的在途操作。</summary>
    /// <param name="meetingId">会议标识。</param>
    public void AbortMeeting(Guid meetingId)
    {
        ConnectionBinding[] bindings;
        lock (sync) bindings = connections.Values.Where(value => value.MeetingId == meetingId).ToArray();
        foreach (var binding in bindings) binding.Abort();
    }

    private sealed record ConnectionBinding(Guid MeetingId, Guid ParticipantId, Action Abort);
}
