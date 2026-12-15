using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.Scenes;

/// <summary>按房间、场景代次与成员身份接收扩展发件箱的定向事件。</summary>
/// <param name="db">持久化收件记录的核心数据库。</param>
/// <param name="notifications">唤醒已提交事件的收件人。</param>
/// <param name="activities">向有权查看任务的成员推送状态。</param>
internal sealed class SceneInbox(RoundTableMeetingDbContext db, CommittedNotifications notifications, SceneActivities activities)
{
    internal async Task Receive(string id, SceneDelivery delivery, CancellationToken ct)
    {
        if (id == "meeting" && delivery.Purpose == SceneDeliveryPurpose.ActionRequired &&
            activities.IsClosed(delivery))
        {
            await activities.Settle(delivery.Room, delivery.Recipient, delivery.Epoch, delivery.Id, ct);
            return;
        }
        SessionInboxEntry? inserted = null;
        SessionInboxEntry? withdrawn = null;
        using var tx=await db.Database.BeginTransactionAsync(ct);
        if (await db.Set<RoomScene>().AnyAsync(scene => scene.MeetingId == delivery.Room &&
            scene.Generation == delivery.Generation && scene.ExtensionId == id &&
            db.Meetings.Any(room => room.ID == scene.MeetingId && room.LifecycleState == MeetingLifecycleState.Active), ct))
        {
            var recipient=await db.MeetingParticipants.FirstOrDefaultAsync(m=>m.ID==delivery.Recipient && m.MeetingId==delivery.Room &&
                m.RemovalEpoch==delivery.Epoch && m.MembershipState==MeetingMembershipState.Joined && m.ParticipantType==ParticipantType.Agent,ct);
            if (recipient != null && delivery.WithdrawActionId is Guid actionId)
            {
                var target = db.Set<SessionInboxEntry>().Where(e => e.ID == actionId &&
                    e.MeetingId == delivery.Room && e.SceneGeneration == delivery.Generation &&
                    e.ParticipantId == delivery.Recipient && e.RemovalEpoch == delivery.Epoch &&
                    e.Purpose == "ActionRequired" && !e.Withdrawn && !e.Completed);
                withdrawn = await target.AsNoTracking().SingleOrDefaultAsync(ct);
                if (withdrawn != null)
                    await target.ExecuteUpdateAsync(s => s.SetProperty(e => e.Completed, true)
                        .SetProperty(e => e.Withdrawn, true), ct);
            }
            else if (recipient!=null && !await db.Set<SessionInboxEntry>().AnyAsync(e=>e.ID==delivery.Id,ct))
            {
                var guide = id == "meeting" ? RoomChat.Extension.MeetingScene.GuideForMeeting(delivery) : delivery.Guide;
                inserted = new SessionInboxEntry(delivery.Id,recipient,delivery.Purpose.ToString(),guide) {
                    SceneGeneration=delivery.Generation,
                    SceneDataJson=delivery.SceneData?.GetRawText(),
                    ActivityRecipients=delivery.ActivityRecipients is null ? "*" : JsonSerializer.Serialize(delivery.ActivityRecipients)
                };
                db.Add(inserted);
                await db.SaveChangesAsync(ct);
            }
        }
        await tx.CommitAsync(ct);
        if (withdrawn != null)
        {
            await activities.EndAction(withdrawn, delivery.Generation);
            notifications.Member(delivery.Recipient);
        }
        if (inserted != null) notifications.Member(delivery.Recipient);
        if (inserted != null && delivery.Purpose == SceneDeliveryPurpose.ActionRequired)
            await activities.Publish(delivery.Room, delivery.Generation, SceneActivities.TaskState(inserted,"pending",1));
    }
}
