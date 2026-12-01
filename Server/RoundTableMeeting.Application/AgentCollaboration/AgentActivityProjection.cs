using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Application.AgentCollaboration;

// This payload has no clock or registry dependency. Equal revisions must project equal
// visible facts, even when the read happens after a lease deadline or a registry loss.
/// <summary>Agent活动状态载荷。</summary>
/// <param name="State">状态。</param>
/// <param name="ActiveTaskId">处于活动状态任务标识。</param>
/// <param name="FailureCode">失败代码。</param>
/// <param name="Reason">原因。</param>
/// <param name="RetryExhausted">是否已耗尽重试次数。</param>
/// <param name="NextRetryAt">下一次重试时间。</param>
/// <param name="ConnectionDisposition">连接处理方式。</param>
internal sealed record AgentActivityPayload(string State, Guid? ActiveTaskId, string? FailureCode,
    string Reason, bool? RetryExhausted, DateTimeOffset? NextRetryAt, string? ConnectionDisposition)
{
    /// <summary>构造对外可见的活动状态。</summary>
    /// <param name="connection">连接。</param>
    /// <returns>Agent活动状态载荷。</returns>
    public static AgentActivityPayload Build(AgentConnectionSession? connection)
    {
        var disposition = connection is null ? null : connection.BindingVersion > 1 ? "resumed"
            : connection.ConnectionGeneration > 1 ? "taken_over" : "created";
        if (connection is null || connection.State is AgentConnectionState.Disconnected or AgentConnectionState.Superseded)
            return new("disconnected", null, null, connection?.DisconnectReason ?? "connection_disconnected", null, null, disposition);
        if (connection.State == AgentConnectionState.Activating)
            return new("blocked", null, null, "activating", null, null, disposition);
        return new("waiting", null, null, "waiting", null, null, disposition);
    }

    /// <summary>将持久化活动状态转换为客户端使用的数据。</summary>
    /// <param name="cursor">当前读取位置。</param>
    /// <returns>Agent活动状态。</returns>
    public AgentActivityDto ToDto(AgentContextCursor cursor) => new(cursor.MeetingId, cursor.ParticipantId, State,
        ActiveTaskId, FailureCode, cursor.ActivityChangedAtUtc)
    { Revision = cursor.ActivityRevision, Reason = Reason, RetryExhausted = RetryExhausted, NextRetryAt = NextRetryAt, ConnectionDisposition = ConnectionDisposition };
}
