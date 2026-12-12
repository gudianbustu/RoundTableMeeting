using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Scenes;

/// <summary>通知当前房间的场景页面重新读取成员名单。</summary>
/// <param name="scopes">读取已提交成员名单的作用域。</param>
/// <param name="logger">记录发送失败。</param>
public sealed class SceneRosterNotifications(IServiceScopeFactory scopes,
    ILogger<SceneRosterNotifications> logger)
{
    internal async Task PublishAsync(Guid room)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
            var audience = await (from scene in db.Set<RoomScene>()
                join member in db.MeetingParticipants on scene.MeetingId equals member.MeetingId
                where scene.MeetingId == room && db.Meetings.Any(m => m.ID == room && m.LifecycleState == MeetingLifecycleState.Active)
                    && member.UserId.HasValue && member.ParticipantType == ParticipantType.Human
                    && member.MembershipState == MeetingMembershipState.Joined
                select new { scene.Generation, User = member.UserId!.Value }).Distinct().ToArrayAsync();
            if (audience.Length > 0)
                await scope.ServiceProvider.GetRequiredService<IHubContext<SceneWebHub>>().Clients.Groups(audience.Select(p => SceneWebHub.Group(room, p.Generation, p.User)).ToArray())
                    .SendAsync("membersChanged");
        }
        catch (Exception ex) { logger.LogWarning(ex, "无法通知房间 {Room} 刷新成员名单", room); }
    }
}
