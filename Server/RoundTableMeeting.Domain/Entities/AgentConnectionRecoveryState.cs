using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

/// <summary>Agent 在会议中的连接会话。</summary>
public sealed partial class AgentConnectionSession
{
    /// <summary>可靠性模式。</summary>
    public string ReliabilityMode { get; private set; } = "explicit_ack_v1";
    /// <summary>用于区分新旧连接的代次。</summary>
    public long ConnectionGeneration { get; private set; } = 1;
    /// <summary>用于识别失效绑定的版本号。</summary>
    public long BindingVersion { get; private set; } = 1;
    /// <summary>恢复密钥的哈希值。</summary>
    public string? RecoveryKeyHash { get; private set; }
    /// <summary>租约到期时间（UTC）。</summary>
    public DateTimeOffset? LeaseExpiresAtUtc { get; private set; }
    /// <summary>断开连接原因。</summary>
    public string? DisconnectReason { get; private set; }
    /// <summary>连接已被新连接接管按连接标识。</summary>
    public Guid? SupersededByConnectionId { get; private set; }

    /// <summary>创建等待激活的连接记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="characterLimit">字符最大返回条数。</param>
    /// <param name="binding">用于核对连接归属的传输绑定。</param>
    /// <param name="generation">代次。</param>
    /// <param name="recoveryKeyHash">恢复密钥的哈希值。</param>
    /// <param name="now">本次操作使用的时间。</param>
    /// <returns>Agent 在会议中的连接会话。</returns>
    public static AgentConnectionSession CreateActivating(Guid meetingId, Guid participantId, int characterLimit,
        string binding, long generation, string recoveryKeyHash, DateTimeOffset now)
    {
        if (generation is < 1 or > MaximumSequence) throw new ArgumentOutOfRangeException(nameof(generation));
        if (recoveryKeyHash is not { Length: 64 } || recoveryKeyHash.Any(character => !Uri.IsHexDigit(character)))
            throw new ArgumentException("Invalid recovery digest.");
        var connection = new AgentConnectionSession(meetingId, participantId, characterLimit, binding, now);
        connection.ConnectionGeneration = generation;
        connection.RecoveryKeyHash = recoveryKeyHash.ToUpperInvariant();
        connection.State = AgentConnectionState.Activating;
        return connection;
    }

    /// <summary>激活匹配的连接绑定。</summary>
    /// <param name="expectedBindingVersion">用于排除过期写入的预期绑定版本。</param>
    /// <param name="now">本次操作使用的时间。</param>
    /// <param name="leaseSeconds">租约秒数。</param>
    /// <returns>成功完成激活匹配的连接绑定时为 true。</returns>
    public bool Activate(long expectedBindingVersion, DateTimeOffset now, int leaseSeconds)
    {
        if (State != AgentConnectionState.Activating || BindingVersion != expectedBindingVersion) return false;
        EnsureActivityTime(now);
        ArgumentOutOfRangeException.ThrowIfLessThan(leaseSeconds, 1);
        var expires = now.AddSeconds(leaseSeconds);
        State = AgentConnectionState.Connected;
        ConnectedAtUtc = now;
        LastActivityAtUtc = now;
        DisconnectedAtUtc = null;
        DisconnectReason = null;
        LeaseExpiresAtUtc = expires;
        return true;
    }

    /// <summary>开始恢复连接并更新传输绑定。</summary>
    /// <param name="expectedBindingVersion">用于排除过期写入的预期绑定版本。</param>
    /// <param name="newBinding">恢复连接后使用的新传输绑定。</param>
    /// <param name="now">本次操作使用的时间。</param>
    /// <returns>成功完成开始恢复连接并更新传输绑定时为 true。</returns>
    public bool BeginResume(long expectedBindingVersion, string newBinding, DateTimeOffset now)
    {
        if (ReliabilityMode != "explicit_ack_v1" || State is not (AgentConnectionState.Connected or AgentConnectionState.Disconnected)
            || BindingVersion != expectedBindingVersion) return false;
        EnsureActivityTime(now);
        var normalized = NormalizeBinding(newBinding);
        if (normalized == McpTransportBinding) throw new ArgumentException("Resume requires a new transport binding.");
        if (BindingVersion == MaximumSequence) throw new InvalidOperationException("Binding version is exhausted.");
        BindingVersion++;
        McpTransportBinding = normalized;
        State = AgentConnectionState.Activating;
        LastActivityAtUtc = now;
        DisconnectedAtUtc = null;
        DisconnectReason = null;
        LeaseExpiresAtUtc = null;
        return true;
    }

    /// <summary>延长当前连接租约的有效期。</summary>
    /// <param name="expectedBindingVersion">用于排除过期写入的预期绑定版本。</param>
    /// <param name="now">本次操作使用的时间。</param>
    /// <param name="leaseSeconds">租约秒数。</param>
    /// <param name="waitSeconds">最长等待时间（秒）。</param>
    /// <param name="safetySeconds">安全余量（秒）。</param>
    /// <returns>成功完成延长当前连接租约的有效期时为 true。</returns>
    public bool Renew(long expectedBindingVersion, DateTimeOffset now, int leaseSeconds, int? waitSeconds = null, int safetySeconds = 0)
    {
        if (State != AgentConnectionState.Connected || ReliabilityMode != "explicit_ack_v1" || BindingVersion != expectedBindingVersion
            || LeaseExpiresAtUtc is not DateTimeOffset expires || now >= expires) return false;
        EnsureActivityTime(now);
        ArgumentOutOfRangeException.ThrowIfLessThan(leaseSeconds, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(safetySeconds);
        if (waitSeconds is < 1) throw new ArgumentOutOfRangeException(nameof(waitSeconds));
        var next = now.AddSeconds(leaseSeconds);
        if (waitSeconds is int wait)
        {
            var waitExpires = now.AddSeconds(checked((long)wait + safetySeconds));
            if (waitExpires > next) next = waitExpires;
        }
        LeaseExpiresAtUtc = next > expires ? next : expires;
        LastActivityAtUtc = now;
        return true;
    }

    /// <summary>在绑定版本仍匹配时断开连接并记录原因。</summary>
    /// <param name="expectedBindingVersion">用于排除过期写入的预期绑定版本。</param>
    /// <param name="reason">原因。</param>
    /// <param name="now">本次操作使用的时间。</param>
    /// <returns>成功完成在绑定版本仍匹配时断开连接并记录原因时为 true。</returns>
    public bool DisconnectBinding(long expectedBindingVersion, string reason, DateTimeOffset now)
    {
        if (BindingVersion != expectedBindingVersion || State is not (AgentConnectionState.Activating or AgentConnectionState.Connected)) return false;
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 64) throw new ArgumentException("Disconnect reason is required.");
        Disconnect(now);
        DisconnectReason = reason;
        return true;
    }

    /// <summary>在预期绑定仍然有效时将原连接标记为由新连接接管。</summary>
    /// <param name="replacementConnectionId">替代连接标识。</param>
    /// <param name="now">本次操作使用的时间。</param>
    /// <returns>成功完成在预期绑定仍然有效时将原连接标记为由新连接接管时为 true。</returns>
    public bool Supersede(Guid replacementConnectionId, DateTimeOffset now)
    {
        if (State == AgentConnectionState.Superseded) return false;
        if (replacementConnectionId == Guid.Empty || replacementConnectionId == ID) throw new ArgumentException("A replacement connection is required.");
        EnsureActivityTime(now);
        State = AgentConnectionState.Superseded;
        SupersededByConnectionId = replacementConnectionId;
        DisconnectedAtUtc = now;
        LastActivityAtUtc = now;
        DisconnectReason = "connection_taken_over";
        return true;
    }
}
