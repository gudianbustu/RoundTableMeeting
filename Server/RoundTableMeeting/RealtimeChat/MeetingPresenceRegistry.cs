using System.Collections.Concurrent;

namespace RoundTableMeeting.RealtimeChat;

/// <summary>会议在线状态登记表。</summary>
public sealed class MeetingPresenceRegistry
{
    private readonly ConcurrentDictionary<string, ConnectionBinding> connections = new();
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
            connections[connectionId] = new(meetingId, participantId, abort);
            return connections.Values.Count(value => value.MeetingId == meetingId && value.ParticipantId == participantId) == 1;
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

    /// <summary>获取会议中当前在线的参会者。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <returns>标识列表。</returns>
    public IReadOnlyList<Guid> GetOnline(Guid meetingId)
    {
        lock (sync)
            return connections.Values.Where(value => value.MeetingId == meetingId).Select(value => value.ParticipantId)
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
