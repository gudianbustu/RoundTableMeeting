using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.AgentCollaboration;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;
using System.Text.Json;

namespace RoundTableMeeting.Scenes;

/// <summary>按收件身份投影已提交的 Agent 活动并推送给场景。</summary>
/// <param name="db">当前房间数据库。</param>
/// <param name="catalog">已加载的场景。</param>
/// <param name="hub">页面实时通道。</param>
/// <param name="tracker">连接活动快照。</param>
/// <param name="progress">活动与临时传输。</param>
/// <param name="notifications">待办变更信号。</param>
/// <param name="logger">通知失败日志。</param>
internal sealed class SceneActivities(RoundTableMeetingDbContext db, SceneCatalog catalog,
    IHubContext<SceneWebHub> hub, AgentActivityTracker tracker, MeetingProgress progress,
    CommittedNotifications notifications, ILogger<SceneActivities> logger)
{
    internal static SceneAgentActivity TaskState(SessionInboxEntry row, string state, long version)
    {
        var recipients = row.ActivityRecipients switch
        {
            "*" => null,
            null => new[] { row.ParticipantId },
            var json => JsonSerializer.Deserialize<Guid[]>(json)
        };
        return new(row.ParticipantId, row.ID, state, version, recipients);
    }

    internal async Task<object> Snapshot(Guid room, Guid generation, Guid user, CancellationToken ct)
    {
        using var transaction = await db.Database.BeginTransactionAsync(ct);
        var members = db.MeetingParticipants.Where(p => p.MeetingId == room && p.MembershipState == MeetingMembershipState.Joined
            && db.Meetings.Any(r => r.ID == room && r.LifecycleState == MeetingLifecycleState.Active));
        var viewer = await members.Where(p => p.UserId == user && p.ParticipantType == ParticipantType.Human)
            .Select(p => (Guid?)p.ID).SingleOrDefaultAsync(ct) ?? throw new BadHttpRequestException("房间成员身份失效。",404);
        if (!await db.Set<RoomScene>().AnyAsync(s => s.MeetingId == room && s.Generation == generation, ct))
            throw new BadHttpRequestException("场景已切换。",409);
        var rows = await (from row in db.Set<SessionInboxEntry>() join p in members on row.ParticipantId equals p.ID
            where row.MeetingId == room && row.SceneGeneration == generation && row.RemovalEpoch == p.RemovalEpoch &&
                !row.Completed && !row.Withdrawn && row.Purpose == "ActionRequired" select row).AsNoTracking().ToArrayAsync(ct);
        var agents = await members.Where(p => p.ParticipantType == ParticipantType.Agent).Select(p => p.ID).ToArrayAsync(ct);
        var connections = tracker.GetSnapshot(room, viewer).ToDictionary(x => x.ParticipantId);
        var membership = await members.ToDictionaryAsync(p => p.ID, p => p.RemovalEpoch, ct);
        var meeting = await db.Set<RoomScene>().AnyAsync(s => s.MeetingId == room && s.Generation == generation && s.ExtensionId == "meeting", ct);
        var tasks = rows.Where(r => !meeting || !r.Claimed)
            .Select(r => TaskState(r, r.Claimed ? "processing" : "pending", r.Claimed ? 2 : 1));
        var work = progress.Snapshot(room, generation).Where(w =>
            membership.TryGetValue(w.Member, out var epoch) && w.Epoch == epoch &&
            (!w.Peer.HasValue || membership.ContainsKey(w.Peer.Value)) &&
            (!w.TaskId.HasValue || rows.Any(r => r.ID == w.TaskId))).Select(w => w.View);
        return agents.Select(id => connections.TryGetValue(id, out var a)
                ? new SceneAgentActivity(id, null, a.State, a.Revision, null)
                : new SceneAgentActivity(id, null, "offline", 0, null))
            .Concat(tasks).Concat(work)
            .Where(a => a.Recipients == null || a.Recipients.Contains(viewer))
            .Select(a => a with { Generation = generation }).ToArray();
    }

    private IQueryable<SessionInboxEntry> Open(Guid room, Guid member, long epoch, Guid eventId) =>
        db.Set<SessionInboxEntry>().Where(r => r.MeetingId == room && r.ParticipantId == member &&
            r.RemovalEpoch == epoch && r.ID == eventId && !r.Completed && !r.Withdrawn &&
            (r.SceneGeneration == null || db.Set<RoomScene>().Any(s => s.MeetingId == room && s.Generation == r.SceneGeneration)) &&
            db.Meetings.Any(m => m.ID == room && m.LifecycleState == MeetingLifecycleState.Active) &&
            db.MeetingParticipants.Any(p => p.ID == member && p.MeetingId == room && p.RemovalEpoch == epoch &&
                p.MembershipState == MeetingMembershipState.Joined));

    private Task<bool> Business(SessionInboxEntry row, CancellationToken ct) =>
        db.Set<RoomScene>().AnyAsync(s => s.MeetingId == row.MeetingId && s.Generation == row.SceneGeneration &&
            s.ExtensionId == "meeting" && row.Purpose == "ActionRequired", ct);

    internal async Task<SimpleMeetingTools.Delivery?> Claim(SessionEventBinding binding, Guid eventId, CancellationToken ct,
        bool allowClaimed = false, Action? beforeClaim = null)
    {
        var (room, member, epoch) = binding;
        var query = Open(room, member, epoch, eventId);
        var row = await query.AsNoTracking().SingleOrDefaultAsync(ct);
        if (row == null) return null;
        var business = await Business(row, ct);
        if (business && row.Claimed && !allowClaimed) return null;
        var source = business ? catalog.Chat.ActionStatus(room, row.SceneGeneration!.Value, member, epoch, eventId) : null;
        if (source is { Closed: true })
        {
            await Settle(room, member, epoch, eventId, ct);
            return null;
        }
        if (row.SceneGeneration is Guid generation && row.Purpose == "ActionRequired" && !row.Claimed)
        {
            if (business) beforeClaim?.Invoke();
            if (await query.Where(r => !r.Claimed).ExecuteUpdateAsync(s => s.SetProperty(r => r.Claimed, true), ct) == 0)
                return null;
            var view = TaskState(row, "processing", 2);
            if (business)
            {
                view = progress.Processing(room, generation, epoch, source?.Message, view);
                notifications.Member(member);
            }
            await Publish(room, generation, view);
        }
        return new("event", Guide: row.Guide, EventId: row.ID, Type: "SessionPromptDelivery", Purpose: row.Purpose)
        {
            BusinessAction = business,
            SceneData = row.SceneDataJson == null ? null : JsonSerializer.Deserialize<JsonElement>(row.SceneDataJson)
        };
    }

    internal async Task<bool> Transition(Guid room, Guid member, long epoch, Guid eventId, CancellationToken ct)
    {
        var row = await Open(room, member, epoch, eventId).AsNoTracking().SingleOrDefaultAsync(ct);
        if (row == null) return true;
        if (await Business(row, ct)) return false;
        await Settle(room, member, epoch, eventId, ct);
        return true;
    }

    internal bool IsClosed(SceneDelivery delivery) => catalog.Chat.ActionStatus(delivery.Room, delivery.Generation,
        delivery.Recipient, delivery.Epoch, delivery.Id) is { Closed: true };

    internal async Task CheckAction(SceneContext context, long epoch, Guid task, CancellationToken ct)
    {
        var row = await db.Set<SessionInboxEntry>().AsNoTracking().SingleOrDefaultAsync(e =>
            e.MeetingId == context.Room && e.SceneGeneration == context.Generation && e.ID == task &&
            e.RemovalEpoch == epoch && e.ParticipantId == context.Actor && e.Purpose == "ActionRequired", ct);
        if (row == null || row.Withdrawn || row.Completed &&
            catalog.Chat.ActionStatus(context.Room, context.Generation, context.Actor, epoch, task) is not { Closed: true })
            throw new ArgumentException("此待办不可处理。");
    }

    internal async Task AfterReply(SceneContext context, long epoch, Guid? task, JsonElement input)
    {
        var room = context.Room;
        var member = context.Actor;
        // Reconcile the committed dispatch even on replay. A message may have independent work by now.
        if (task is Guid taskId)
        {
            if (catalog.Chat.ActionStatus(room, context.Generation, member, epoch, taskId) is not { Closed: true }) return;
        }
        else if (input.TryGetProperty("replyToMessageId", out var reply) && reply.ValueKind == JsonValueKind.String &&
            reply.TryGetGuid(out var message))
        {
            task = catalog.Chat.RepliedTask(context, epoch, message);
        }
        if (task is Guid closed)
            await Settle(room, member, epoch, closed, CancellationToken.None);
    }

    internal SceneTransferIntent BindUpload(SceneContext context, long epoch, string owner, Guid activity, SceneTransferIntent upload)
    {
        progress.Owned(context.Room, context.Generation, context.Actor, epoch, owner, activity);
        return upload with { Parameters = new Dictionary<string, string>(upload.Parameters) { ["activityId"] = activity.ToString("D") } };
    }

    internal async Task<SceneAgentActivity?> StartTransfer(Guid room, Guid generation, Guid member, SceneTransferIntent intent)
    {
        Guid? message = null;
        Guid? activity = null;
        if (intent.Operation == "chat_download")
        {
            if (!intent.Parameters.TryGetValue("attachmentId", out var file) || !Guid.TryParse(file, out var attachment)) return null;
            message = catalog.Chat.AttachmentMessage(room, attachment);
            if (!message.HasValue) return null;
        }
        else if (intent.Operation == "chat_upload" && intent.Parameters.TryGetValue("activityId", out var id)
            && Guid.TryParse(id, out var upload)) activity = upload;
        else return null;
        var view = progress.BeginTransfer(room, generation, member, message, activity);
        if (view != null) await Publish(room, generation, view);
        return view;
    }

    internal async Task Settle(Guid room, Guid member, long epoch, Guid eventId, CancellationToken ct)
    {
        var query = Open(room, member, epoch, eventId);
        var row = await query.AsNoTracking().SingleOrDefaultAsync(ct);
        if (row == null || await query.ExecuteUpdateAsync(s => s.SetProperty(r => r.Completed, true), ct) == 0) return;
        if (row.SceneGeneration is Guid generation && row.Purpose == "ActionRequired")
            await EndAction(row, generation);
        notifications.Member(member);
    }

    internal async Task EndAction(SessionInboxEntry row, Guid generation)
    {
        var closed = progress.End(w => w.Room == row.MeetingId && w.Generation == generation &&
            w.Member == row.ParticipantId && w.Epoch == row.RemovalEpoch && w.TaskId == row.ID);
        foreach (var view in closed.Where(v => v.ActivityId != row.ID))
            await Publish(row.MeetingId, generation, view);
        await Publish(row.MeetingId, generation, TaskState(row, "completed", 3));
    }

    internal async Task End(Guid room, Func<MeetingProgress.Work, bool> match)
    {
        foreach (var view in progress.End(w => w.Room == room && match(w)))
            await Publish(room, view.Generation, view);
    }

    internal async Task<object> Report(SceneContext context, long epoch, string owner, JsonElement input, CancellationToken ct)
    {
        var room = context.Room;
        var generation = context.Generation;
        var member = context.Actor;
        var action = input.TryGetProperty("action", out var op) && op.ValueKind == JsonValueKind.String ? op.GetString() : null;
        string[] fields = action switch
        {
            "start" => ["action", "text", "taskId", "messageId"],
            "update" => ["action", "text", "activityId"],
            "finish" => ["action", "activityId"],
            _ => throw new ArgumentException("请选择 start、update 或 finish。")
        };
        if (input.EnumerateObject().Any(p => !fields.Contains(p.Name))) throw new ArgumentException("活动参数无效。");
        Guid? Id(string field) => !input.TryGetProperty(field, out var value) ? null :
            value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id) && id != Guid.Empty
                ? id : throw new ArgumentException("活动标识无效。");
        var text = input.TryGetProperty("text", out var note) && note.ValueKind == JsonValueKind.String
            ? AgentActivityTracker.NormalizeActivityNote(note.GetString(), "") : "";
        if (action != "finish" && string.IsNullOrWhiteSpace(text)) throw new ArgumentException("请简述当前工作。");
        SceneAgentActivity view;
        if (action == "start")
        {
            var source = catalog.Chat.ResolveWork(context, Id("taskId"), Id("messageId"));
            var task = source.TaskId;
            if (task is Guid taskId)
            {
                var claimed = await Claim(new(room, member, epoch), taskId, ct, allowClaimed: true);
                if (claimed?.BusinessAction != true)
                {
                    if (Id("taskId").HasValue || !await db.Set<SessionInboxEntry>().AnyAsync(e => e.ID == taskId &&
                        e.MeetingId == room && e.RemovalEpoch == epoch && e.ParticipantId == member &&
                        e.SceneGeneration == generation && e.Completed && !e.Withdrawn, ct))
                        throw new ArgumentException("待办无效或尚未完成投递，请重新核对。");
                    task = null;
                }
            }
            view = progress.Start(room, generation, member, epoch, source.Message, task, source.Peer, owner, text);
        }
        else
        {
            var id = Id("activityId") ?? throw new ArgumentException("缺少 activityId。");
            var work = progress.Owned(room, generation, member, epoch, owner, id);
            if (action == "finish")
            {
                await End(room, w => w.Generation == generation && w.Member == member && w.Epoch == epoch &&
                    w.Message == work.Message && w.TaskId == work.TaskId && (w.Owner == null || w.Owner == owner));
                return new { activityId = id, finished = true };
            }
            if (work.TaskId.HasValue && !await Open(room, member, epoch, work.TaskId.Value).AnyAsync(ct))
                throw new ArgumentException("待办已结束。");
            if (work.Peer.HasValue && !context.GetMembers().Any(m => m.ParticipantId == work.Peer &&
                m.MembershipState == SceneMembershipState.Joined)) throw new ArgumentException("私聊对方已离场。");
            view = progress.Update(work, text);
        }
        await Publish(room, generation, view);
        return new { view.ActivityId, taskId = view.EventId, view.Version, view.ExpiresAt };
    }

    internal async Task Publish(Guid room, Guid? generation, SceneAgentActivity activity)
    {
        try
        {
            var scene = await db.Set<RoomScene>().AsNoTracking().SingleOrDefaultAsync(s => s.MeetingId == room &&
                db.Meetings.Any(m => m.ID == room && m.LifecycleState == MeetingLifecycleState.Active));
            if (scene?.ExtensionId is not string id || generation.HasValue && generation != scene.Generation ||
                !catalog.Entries.TryGetValue(id, out var entry)) return;
            activity = activity with { Generation = scene.Generation };
            catalog.Notify(entry,new("agent.activity",room,scene.Generation,activity.Member) { Activity = activity });
            var members = db.MeetingParticipants.Where(m => m.MeetingId == room && m.UserId.HasValue &&
                m.ParticipantType == ParticipantType.Human && m.MembershipState == MeetingMembershipState.Joined);
            if (activity.Recipients is { } recipients)
                members = members.Where(m => recipients.Contains(m.ID));
            var users = await members.Select(m => m.UserId!.Value).Distinct().ToArrayAsync();
            if (users.Length > 0)
                await hub.Clients.Groups(users.Select(u => SceneWebHub.Group(room,scene.Generation,u)).ToArray())
                    .SendAsync("agentActivity",activity);
        }
        catch (Exception ex) { logger.LogWarning(ex,"无法推送房间 {Room} 的 Agent 活动",room); }
    }
}
