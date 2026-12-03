using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>将已提交的 Agent 活动状态和在线状态变化通知会议订阅者。</summary>
public interface IAgentActivityNotifier
{
    /// <summary>唤醒等待会议删除进度的处理程序。</summary>
    /// <param name="activity">活动状态。</param>
    /// <param name="notifyPresence">是否同时发布参会者在线状态。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    Task NotifyAsync(AgentActivityDto activity, bool notifyPresence = false, CancellationToken cancellationToken = default);

    /// <summary>仅向指定参会者集合定向通知活动状态变化，不向公开会议分组广播。</summary>
    /// <param name="activity">活动状态。</param>
    /// <param name="participantIds">允许接收本次通知的参会者标识集合。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    Task NotifyParticipantsAsync(AgentActivityDto activity, IReadOnlySet<Guid> participantIds, CancellationToken cancellationToken = default)
        => NotifyAsync(activity, notifyPresence: false, cancellationToken);

    /// <summary>在公开基线变更与私聊修订并存时执行双路径推送：公开分组（排除私聊参与方）接收公开修订号，原私聊双方接收内部修订号。</summary>
    /// <param name="publicActivity">面向公开分组的连续修订号事件。</param>
    /// <param name="privateActivity">面向原私聊参与方的内部修订号事件。</param>
    /// <param name="privateParticipantIds">需接收内部修订号的原私聊参与方集合。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    async Task NotifyPublicAndPrivateAsync(AgentActivityDto publicActivity, AgentActivityDto privateActivity, IReadOnlySet<Guid> privateParticipantIds, CancellationToken cancellationToken = default)
    {
        await NotifyAsync(publicActivity, notifyPresence: false, cancellationToken);
        await NotifyAsync(privateActivity, notifyPresence: false, cancellationToken);
    }
}
