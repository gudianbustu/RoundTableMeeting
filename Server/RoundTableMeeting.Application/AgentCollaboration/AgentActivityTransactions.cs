using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Domain.UnitOfWork;

namespace RoundTableMeeting.Application.AgentCollaboration;

/// <summary>Compares committed-visible Agent facts once per transaction, including raw conditional SQL writes. Agent活动状态事务执行器。</summary>
/// <param name="transactions">会议事务执行器。</param>
/// <param name="unitOfWork">登记实体变更并提交的工作单元。</param>
/// <param name="participants">会议中的参会身份及成员状态仓储。</param>
/// <param name="agents">Agent协作仓储。</param>
/// <param name="time">提供当前时间的时钟。</param>
public sealed class AgentActivityTransactions(IMeetingTransactionService transactions, IUnitOfWork unitOfWork,
    IMeetingParticipantRepository participants, IAgentCollaborationRepository agents, TimeProvider time)
    : IScopedDependency<AgentActivityTransactions>
{
    /// <summary>本次事务中可见状态发生变化的参会者。</summary>
    public IReadOnlyList<Guid> ChangedParticipants { get; private set; } = [];
    /// <summary>事务完成后的参会者活动快照。</summary>
    public IReadOnlyList<AgentActivityDto> Snapshots { get; private set; } = [];

    /// <summary>在会议事务内比较操作前后的活动快照并更新发生变化的修订号。</summary>
    /// <typeparam name="T">操作返回的数据类型。</typeparam>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="action">在同一事务中执行的业务回调。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>事务成功提交后，业务回调返回的值。</returns>
    public async Task<T> RunAsync<T>(Guid meetingId, Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default)
    {
        ChangedParticipants = [];
        Snapshots = [];
        var outcome = await transactions.RunAsync(async token =>
        {
            var before = await ReadStatesAsync(meetingId, token);
            var result = await action(token);
            // Flush only; the enclosing transaction remains responsible for physical commit/rollback.
            await unitOfWork.CommitAsync(token);
            var after = await ReadStatesAsync(meetingId, token);
            var changed = new List<Guid>();
            foreach (var (id, state) in after)
            {
                if (before.TryGetValue(id, out var previous) && previous.Payload == state.Payload) continue;
                state.Cursor.RecordActivityChange(time.GetUtcNow());
                unitOfWork.RegisterEdit(state.Cursor);
                changed.Add(id);
            }
            return (Result: result, Changed: changed, Snapshot: after.Values.Select(state => state.Payload.ToDto(state.Cursor)).ToArray());
        }, cancellationToken);
        ChangedParticipants = outcome.Changed;
        Snapshots = outcome.Snapshot;
        return outcome.Result;
    }

    /// <summary>从已提交的数据读取参会者活动快照。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>Agent活动状态列表。</returns>
    public Task<IReadOnlyList<AgentActivityDto>> ReadPersistedAsync(Guid meetingId, CancellationToken cancellationToken = default)
        => transactions.RunAsync<IReadOnlyList<AgentActivityDto>>(async token =>
            (await ReadStatesAsync(meetingId, token)).Values.Select(state => state.Payload.ToDto(state.Cursor)).ToArray(), cancellationToken);

    private async Task<Dictionary<Guid, (AgentContextCursor Cursor, AgentActivityPayload Payload)>> ReadStatesAsync(Guid meetingId, CancellationToken token)
    {
        var result = new Dictionary<Guid, (AgentContextCursor, AgentActivityPayload)>();
        foreach (var participant in (await participants.ListAsync(meetingId, token)).Where(item => item.ParticipantType == ParticipantType.Agent))
        {
            var cursor = await agents.FindCursorAsync(meetingId, participant.ID, token);
            if (cursor is null) continue;
            var connection = cursor.CurrentConnectionId is Guid connectionId
                ? await agents.FindConnectionAsync(meetingId, connectionId, token) : null;
            if (connection is not null && connection.Transport != AgentConnectionSession.ParticipantSequenceTransport) continue;
            result[participant.ID] = (cursor, AgentActivityPayload.Build(connection));
        }
        return result;
    }
}
