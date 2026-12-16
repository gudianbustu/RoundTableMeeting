using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.RoomChat.Domain.Entities;
using RoundTableMeeting.RoomChat.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.RoomChat.Extension;

public sealed partial class MeetingScene
{
    private const string WelcomeGuide = "欢迎进入会议讨论。请通过 scene_tools(room) 查看当前场景的工具。通过 next 等待会议消息；收到点名或私聊后，用 scene_call 调用 reply，传入待办 taskId 和回复正文；可选接话也可以调用 skip。";

    public static string GuideForMeeting(SceneDelivery delivery) =>
        delivery.Purpose == SceneDeliveryPurpose.ActionRequired || delivery.Guide == WelcomeGuide
            ? delivery.Guide + "\n" + ActivityGuide : delivery.Guide;

    public const string ActivityGuide = "普通回复无需汇报。复杂工作开始前用 scene_call 调用 report_activity，传 action=start、taskId（从历史接手用 messageId）和 text 简述当前工作。阶段切换和耗时调用前用 action=update、activityId 和 text 更新。独立工作结束用 action=finish 和 activityId。无需定时汇报，不含内部思考。";

    public sealed record WorkSource(Guid Message, Guid? TaskId, Guid? Peer);

    public WorkSource ResolveWork(SceneContext context, Guid? taskId, Guid? messageId)
    {
        if (taskId.HasValue == messageId.HasValue || !context.Agents.TryGetValue(context.Actor, out var epoch))
            throw new ArgumentException("请指定本人待办 taskId 或本人可处理的 messageId。");
        using var db = database.Open();
        var tasks = db.Set<MeetingDispatch>().Where(d => d.Room == context.Room && d.Generation == context.Generation &&
            d.Recipient == context.Actor && d.Epoch == epoch && d.MemberTaskId == null &&
            !d.DesktopNotification && !d.NotificationOnly && !d.Skipped && d.ReplyId == null);
        var task = taskId.HasValue ? tasks.SingleOrDefault(d => d.Id == taskId) :
            tasks.SingleOrDefault(d => d.MessageId == messageId);
        if (taskId.HasValue && task == null) throw new ArgumentException("当前成员没有此待办。");
        var id = task?.MessageId ?? messageId;
        if (task == null && db.Set<MeetingDispatch>().Any(d => d.Room == context.Room &&
            d.Generation == context.Generation && d.MessageId == id && d.RoutingJson != null && !d.HandedOff))
            throw new ArgumentException("此消息正在投递，请稍后重试。");
        var message = Visible(db, context).SingleOrDefault(m => m.ID == id);
        if (message?.AuthorParticipantId is not Guid author || author == context.Actor)
            throw new ArgumentException("找不到本人可处理的消息。");
        if (message.Visibility == "private")
        {
            if (message.RecipientParticipantId != context.Actor || !context.GetMembers().Any(m =>
                m.ParticipantId == author && m.MembershipState == SceneMembershipState.Joined))
                throw new ArgumentException("当前私聊不可用。");
            return new(message.ID, task?.Id, author);
        }
        if (task == null && !db.MessageMentions.Any(m => m.MessageId == message.ID &&
            m.TargetParticipantId == context.Actor))
            throw new ArgumentException("此消息没有点名当前成员。");
        return new(message.ID, task?.Id, null);
    }

    public (Guid Message, bool Closed)? ActionStatus(Guid room, Guid generation, Guid member, long epoch, Guid task)
    {
        using var db = database.Open();
        var row = db.Set<MeetingDispatch>().AsNoTracking().SingleOrDefault(d => d.Id == task &&
            d.Room == room && d.Generation == generation && d.Recipient == member && d.Epoch == epoch &&
            d.MemberTaskId == null && !d.NotificationOnly && !d.DesktopNotification);
        return row == null ? null : (row.MessageId, row.ReplyId.HasValue || row.Skipped);
    }

    public Guid? RepliedTask(SceneContext context, long epoch, Guid message)
    {
        using var db = database.Open();
        return db.Set<MeetingDispatch>().Where(d => d.Room == context.Room && d.Generation == context.Generation &&
            d.MessageId == message && d.Recipient == context.Actor && d.Epoch == epoch && d.MemberTaskId == null &&
            !d.DesktopNotification && !d.NotificationOnly && d.ReplyId != null).Select(d => (Guid?)d.Id).SingleOrDefault();
    }

    public Guid? AttachmentMessage(Guid room, Guid attachment)
    {
        using var db = database.Open();
        return db.Set<MeetingAttachment>().Where(a => a.MeetingId == room && a.ID == attachment)
            .Select(a => a.MessageId).SingleOrDefault();
    }
}
