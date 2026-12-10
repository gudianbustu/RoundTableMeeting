using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Application.EventBus;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.RealtimeChat;

/// <summary>在专用工作单元中读取本场授权名单并发布已确认的运行时状态。</summary>
/// <param name="scopes">为每次状态变更提供独立作用域。</param>
public sealed class MemberStateEvents(IServiceScopeFactory scopes)
{
    /// <summary>登记一个成员的状态变更；可见范围由服务端的公开与私聊投影确定。</summary>
    /// <param name="meetingId">状态所属会议。</param>
    /// <param name="subject">变更的参会身份。</param>
    /// <param name="presence">连接可达性变化。</param>
    /// <param name="publicActivity">可公开展示的活动。</param>
    /// <param name="privateActivity">只向指定身份展示的活动。</param>
    /// <param name="privateParticipants">可见私聊活动的身份。</param>
    /// <param name="ct">取消信号。</param>
    public async Task PublishAsync(Guid meetingId, Guid subject, ParticipantPresenceDto? presence, AgentActivityDto? publicActivity,
        AgentActivityDto? privateActivity, IReadOnlySet<Guid>? privateParticipants, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IMeetingTransactionService>().RunAsync(async token =>
        {
            if (await services.GetRequiredService<IMeetingRepository>().FindActiveByIdAsync(meetingId, token) is null) return false;
            var roster = await services.GetRequiredService<IMeetingParticipantRepository>().ListAsync(meetingId, token);
            var bus = services.GetRequiredService<IEventBus>();
            if (publicActivity is not null || privateActivity is not null)
                bus.Publish(new AgentActivityChanged(meetingId, subject, roster, publicActivity, privateActivity, privateParticipants));
            if (presence is not null) bus.Publish(new ParticipantPresenceChanged(meetingId, subject, roster, presence));
            return true;
        }, ct);
        if (presence is not null) await services.GetRequiredService<Scenes.SceneRosterNotifications>().PublishAsync(meetingId);
        var activities = services.GetRequiredService<Scenes.SceneActivities>();
        if (publicActivity != null)
            await activities.Publish(meetingId, null, new(subject,null,publicActivity.State,publicActivity.Revision,null));
        if (privateActivity != null && privateParticipants != null)
            await activities.Publish(meetingId, null, new(subject,null,privateActivity.State,privateActivity.Revision,privateParticipants.ToArray()));
    }
}
