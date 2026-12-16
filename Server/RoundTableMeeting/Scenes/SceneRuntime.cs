using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.RoomChat.Extension;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;
using System.Text.Json;

namespace RoundTableMeeting.Scenes;

/// <summary>以当前房间和成员身份校验场景选择、工具与动作。</summary>
/// <param name="db">核心数据库。</param>
/// <param name="contexts">按需装载成员与头像。</param>
/// <param name="lifecycle">在切换事务中登记场景通知。</param>
/// <param name="changes">交接已经提交的场景通知。</param>
/// <param name="gate">协调房间操作与切换。</param>
/// <param name="catalog">可用场景目录。</param>
/// <param name="notifications">唤醒已提交投递的收件人。</param>
/// <param name="directory">房间目录连接。</param>
/// <param name="hub">当前场景页面连接。</param>
/// <param name="activities">默认会议活动。</param>
internal sealed class SceneRuntime(RoundTableMeetingDbContext db, SceneCatalog catalog, SceneContextFactory contexts,
    SceneLifecycle lifecycle, IRoomChangeListener changes, IMeetingRealtimeGate gate,
    IHubContext<RoomDirectoryHub> directory, IHubContext<SceneWebHub> hub, CommittedNotifications notifications, SceneActivities activities)
{
    private async Task<MeetingParticipant> Member(Guid room, Guid identity, bool agent, CancellationToken ct)
    {
        var member = await db.MeetingParticipants.FirstOrDefaultAsync(m => m.MeetingId == room &&
            (agent ? m.ID == identity && m.ParticipantType == ParticipantType.Agent : m.UserId == identity) &&
            m.MembershipState == MeetingMembershipState.Joined && db.Meetings.Any(r => r.ID == room && r.LifecycleState == MeetingLifecycleState.Active),ct);
        return member ?? throw new BadHttpRequestException("房间成员身份失效。",404);
    }
    internal async Task<object> Status(Guid room, Guid identity, CancellationToken ct)
    {
        await Member(room,identity,false,ct);
        var state = await db.Set<RoomScene>().SingleOrDefaultAsync(r => r.MeetingId == room,ct);
        return new { id=state?.ExtensionId, generation=state?.Generation ?? Guid.Empty,
            scenes=catalog.Entries.Values.Select(e=>new { id=e.Id,name=e.Name,version=catalog.Revision(e),selection=catalog.SelectionKey(e.Id),tags=e.Tags }) };
    }
    internal async Task Select(Guid room, Guid user, string? id, CancellationToken ct, Guid? generation = null, string? selection = null)
    {
        using var admission = catalog.Admission.TryEnter() ?? throw new BadHttpRequestException("场景切换中。",409);
        if (string.IsNullOrWhiteSpace(id)) throw new BadHttpRequestException("请选择可用场景。",400);
        if (!catalog.Entries.ContainsKey(id)) throw new BadHttpRequestException("场景不可用。",404);
        using var lease = await gate.AcquireExclusiveMutationAsync(room, Timeout.InfiniteTimeSpan, ct)
            ?? throw new BadHttpRequestException("房间不可用。", 404);
        using var tx = await db.Database.BeginTransactionAsync(ct);
        await Member(room,user,false,ct);
        if (!await db.Meetings.AnyAsync(m => m.ID == room && m.CreatorUserId == user,ct))
            throw new BadHttpRequestException("只有房主可以切换场景。",403);
        var state = await db.Set<RoomScene>().AsTracking().SingleOrDefaultAsync(r=>r.MeetingId==room,ct);
        if (catalog.SelectionKey(id) != (selection ?? id) ||
            (generation.HasValue || catalog.Origins.ContainsKey(id) || state?.ExtensionId is string prior && catalog.Origins.ContainsKey(prior)) &&
            generation != (state?.Generation ?? Guid.Empty))
            throw new BadHttpRequestException("场景或来源已变化，请刷新。", 409);
        if (state?.ExtensionId == id) return;
        if (state == null) { state=new RoomScene {MeetingId=room}; db.Add(state); }
        var previous = state.ExtensionId;
        var oldGeneration = state.Generation;
        state.ExtensionId=id;
        state.Generation=Guid.NewGuid();
        await db.Set<SessionInboxEntry>().Where(e=>e.MeetingId==room && e.SceneGeneration==oldGeneration && !e.Completed)
            .ExecuteUpdateAsync(set=>set.SetProperty(e=>e.Completed,true).SetProperty(e=>e.Withdrawn,true),ct);
        var agents = await db.MeetingParticipants.Where(m => m.MeetingId == room && m.ParticipantType == ParticipantType.Agent
            && m.MembershipState == MeetingMembershipState.Joined).ToDictionaryAsync(m => m.ID,m => m.RemovalEpoch,ct);
        if (previous != null) lifecycle.Enqueue(previous, new("exit", room, oldGeneration, null));
        lifecycle.Enqueue(id, new("enter", room, state.Generation, null) { Agents = agents });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        foreach (var member in agents.Keys) notifications.Member(member);
        await changes.CommittedAsync(room);
        var users = await MemberAccounts(room);
        await directory.Clients.Groups(users.Select(RoomDirectoryHub.AccountGroup).ToArray()).SendAsync("roomSceneChanged", room);
    }

    private Task<Guid[]> MemberAccounts(Guid room) => db.MeetingParticipants
        .Where(m => m.MeetingId == room && m.ParticipantType == ParticipantType.Human && m.UserId.HasValue
            && m.MembershipState == MeetingMembershipState.Joined)
        .Select(m => m.UserId!.Value).Distinct().ToArrayAsync();

    internal IReadOnlyList<SceneTool> RoomTools => catalog.Chat.ToolsFor(null);

    internal async Task<Guid> ChatGeneration(Guid room, Guid identity, bool agent, CancellationToken ct)
    {
        await Member(room, identity, agent, ct);
        return await db.Set<RoomScene>().Where(s => s.MeetingId == room).Select(s => s.Generation).SingleAsync(ct);
    }

    internal async Task<object> AgentTools(Guid room, Guid member, CancellationToken ct)
    {
        using var admission = catalog.Admission.TryEnter() ?? throw new BadHttpRequestException("场景切换中。",409);
        using var traffic = catalog.Traffic.TryEnter() ?? throw new BadHttpRequestException("场景切换中。",409);
        await Member(room,member,true,ct);
        var state=await db.Set<RoomScene>().SingleOrDefaultAsync(r=>r.MeetingId==room,ct);
        var tools=state?.ExtensionId is string id && catalog.Entries.TryGetValue(id,out var entry) ? ChatTools(entry.Extension, id).ToArray() : [];
        return new {sceneId=state?.ExtensionId,sceneGeneration=state?.Generation,tools};
    }
    private static readonly SceneTool ReportActivity = new("report_activity", MeetingScene.ActivityGuide,
        JsonSerializer.SerializeToElement(new { type = "object", properties = new {
            action = new { type = "string", @enum = new[] { "start", "update", "finish" } },
            taskId = new { type = "string", format = "uuid" }, messageId = new { type = "string", format = "uuid" },
            activityId = new { type = "string", format = "uuid" }, text = new { type = "string" }
        }, required = new[] { "action" }, additionalProperties = false }));

    private IEnumerable<SceneTool> ChatTools(ISceneExtension extension, string? id) =>
        extension.Tools.Concat(catalog.Chat.ToolsFor(extension)).Concat(
            id == "meeting" && MeetingScene.UsesDiscussion(extension) ? [ReportActivity] : Array.Empty<SceneTool>());

    internal async Task<object> Invoke(Guid room, Guid identity, bool agent, string? id, Guid generation, string action, JsonElement input, CancellationToken ct, string? binding = null)
    {
        using var admission = agent ? catalog.Admission.TryEnter() ?? throw new BadHttpRequestException("场景切换中。",409) : null;
        using var traffic = agent ? catalog.Traffic.TryEnter() ?? throw new BadHttpRequestException("场景切换中。",409) : null;
        using var lease = agent ? null : await gate.AcquireSharedAsync(room, ct)
            ?? throw new BadHttpRequestException("房间不可用。", 404);
        var (extension, context, epoch, policyId) = await Resolve(room, identity, agent, id, generation, ct, MeetingScene.IsIndependentRead(action));
        if (agent && input.ValueKind != JsonValueKind.Object)
            throw new BadHttpRequestException("input 必须是对象。", 400);
        if (agent && !ChatTools(extension, policyId).Any(t=>t.Name==action)) throw new BadHttpRequestException("当前场景没有此工具。",404);
        if (policyId == "meeting" && action == "report_activity")
        {
            if (!agent || binding == null) throw new BadHttpRequestException("需要有效的参会绑定。",403);
            return await activities.Report(context, epoch, binding, input, ct);
        }
        Guid? task = null;
        if (agent && policyId == "meeting" && (action is "reply" or "skip" ||
            action == "chat_submit_staged_text" && input.TryGetProperty("destination", out var destination) &&
            destination.GetString() == "reply"))
        {
            task = input.GetProperty("taskId").GetGuid();
            await activities.CheckAction(context, epoch, task.Value, ct);
        }
        if (!catalog.Chat.TryInvoke(extension, policyId, context, action, input, out var result))
        {
            if (action.StartsWith("chat_", StringComparison.Ordinal))
                throw new BadHttpRequestException("当前场景没有此操作。", 404);
            result = extension.Invoke(context, action, input);
        }
        else if (agent && action == "chat_upload_attachment" && input.TryGetProperty("activityId", out var activity))
        {
            if (policyId != "meeting" || binding == null || activity.ValueKind != JsonValueKind.String ||
                !activity.TryGetGuid(out var activityId) || result is not SceneTransferIntent upload)
                throw new ArgumentException("无法关联上传活动。");
            result = activities.BindUpload(context, epoch, binding, activityId, upload);
        }
        else if (agent && policyId == "meeting" && action is "reply" or "skip" or "chat_send_public_message"
            or "chat_send_private_message" or "chat_submit_staged_text")
            await activities.AfterReply(context, epoch, task, input);
        if (context.StateChanged)
        {
            var users = await MemberAccounts(room);
            var groups = users.Select(user => SceneWebHub.Group(room, generation, user)).ToArray();
            await hub.Clients.Groups(groups).SendAsync("sceneEvent", new { id = Guid.NewGuid(), name = "state.changed", payload = new { } });
        }
        return result;
    }
    private async Task<(ISceneExtension, SceneContext, long, string?)> Resolve(Guid room, Guid identity, bool agent, string? id, Guid generation, CancellationToken ct, bool readChat = false)
    {
        var member = await (from participant in db.MeetingParticipants
            join meeting in db.Meetings on participant.MeetingId equals meeting.ID
            where meeting.ID == room && meeting.LifecycleState == MeetingLifecycleState.Active &&
                participant.MembershipState == MeetingMembershipState.Joined &&
                (agent ? participant.ID == identity && participant.ParticipantType == ParticipantType.Agent : participant.UserId == identity)
            select new { participant.ID, participant.RemovalEpoch, Creator = !agent && meeting.CreatorUserId == identity })
            .SingleOrDefaultAsync(ct) ?? throw new BadHttpRequestException("房间成员身份失效。", 404);
        var scene = await db.Set<RoomScene>().SingleOrDefaultAsync(state => state.MeetingId == room, ct);
        if (scene == null || scene.Generation != generation || (id != null && scene.ExtensionId != id))
            throw new BadHttpRequestException($"scene_changed: 当前场景为 {scene?.ExtensionId}，请调用 scene_tools 重新查询。", 409);
        var entry = scene.ExtensionId == null ? null : catalog.Entries.GetValueOrDefault(scene.ExtensionId);
        if (entry == null && !readChat)
            throw new BadHttpRequestException("当前场景不可用。", 404);
        var context = contexts.Create(room, generation, member.ID, member.Creator);
        return (entry?.Extension ?? catalog.Chat, context, member.RemovalEpoch, entry?.Id);
    }

    internal async Task<SceneBinaryResult> Transfer(Guid room, Guid user, string? id, Guid generation, string operation,
        SceneBinaryRequest request, CancellationToken ct, bool agent = false)
    {
        var (extension,context,epoch,_) = await Resolve(room,user,agent,id,generation,ct, operation == "chat_download");
        if (operation.StartsWith("chat_", StringComparison.Ordinal))
        {
            extension = catalog.Chat;
            operation = operation[5..];
        }
        else if (MeetingScene.UsesDiscussion(extension)) extension = catalog.Chat;
        var binary = MeetingScene.Feature<ISceneBinaryExtension>(extension)
            ?? throw new BadHttpRequestException("场景没有二进制通道。",404);
        return await binary.TransferAsync(context, operation, request, Commit, ct);

        async Task Commit(Action write)
        {
            // SQLite reserves the writer for this short transaction, after the body has been read.
            using var transaction = await db.Database.BeginTransactionAsync(ct);
            if (!await db.MeetingParticipants.AnyAsync(m => m.ID == context.Actor && m.MeetingId == room &&
                m.RemovalEpoch == epoch && m.MembershipState == MeetingMembershipState.Joined &&
                db.Meetings.Any(r => r.ID == room && r.LifecycleState == MeetingLifecycleState.Active), ct))
                throw new BadHttpRequestException("房间成员身份失效。", 404);
            if (!await db.Set<RoomScene>().AnyAsync(s => s.MeetingId == room && s.Generation == generation, ct))
                throw new BadHttpRequestException("scene_changed: 上传期间场景已切换。", 409);
            ct.ThrowIfCancellationRequested();
            write();
            await transaction.CommitAsync(CancellationToken.None);
        }
    }

}
