using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Application.RealtimeChat;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>读取本次身份仍可见的待办，复用写入时保存的收件范围、用途和提示词。</summary>
/// <param name="inbox">会议会话的持久化待办。</param>
/// <param name="mapper">将授权消息映射为本身份当前可见的载荷。</param>
public sealed class SessionEventSubscriptions(ISessionInboxRepository inbox, VisibleMessageMapper mapper)
    : ISessionEventSubscriptions, IScopedDependency<ISessionEventSubscriptions>
{
    /// <inheritdoc/>
    public async Task<PendingSessionEvents> ReadAsync(SessionEventBinding binding, CancellationToken ct)
    {
        const int pageSize = 8;
        var leave = await inbox.PendingLeaveAsync(binding.MeetingId, binding.ParticipantId, binding.RemovalEpoch, ct);
        if (leave is not null) return new([], false, new(leave.ID, "SessionPromptDelivery", "ActionRequired", leave.Guide));
        var rows = await inbox.PendingAsync(binding.MeetingId, binding.ParticipantId, binding.RemovalEpoch, pageSize, ct);
        var deliveries = new List<MeetingDelivery<SessionPrompt>>(rows.Count);
        foreach (var row in rows)
        {
            var message = await mapper.MapAsync(row.View, ct);
            deliveries.Add(new(row.EventId, binding.MeetingId, message.Sequence, "SessionPromptDelivery",
                new SessionPrompt(row.Purpose, row.Guide, message)));
        }
        return new(deliveries, rows.Count == pageSize);
    }

    /// <inheritdoc/>
    public Task CompleteAsync(SessionEventBinding binding, IReadOnlyCollection<Guid> eventIds, CancellationToken ct)
        => inbox.CompleteAsync(binding.MeetingId, binding.ParticipantId, binding.RemovalEpoch, eventIds, ct);
}
