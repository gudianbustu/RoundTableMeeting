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
}
