using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using RoundTableMeeting.RealtimeChat;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;
using System.Text.Json;

namespace RoundTableMeeting.Scenes;

/// <summary>以当前房间和成员身份校验场景选择、工具与动作。</summary>
/// <param name="db">核心数据库。</param>
/// <param name="avatars">按房间分配的头像和颜色。</param>
/// <param name="activities">Agent 活动发布。</param>
/// <param name="catalog">可用场景目录。</param>
/// <param name="notifications">唤醒已提交投递的收件人。</param>
/// <param name="directory">房间目录连接。</param>
/// <param name="hub">当前场景页面连接。</param>
internal sealed class SceneRuntime(RoundTableMeetingDbContext db, SceneCatalog catalog, SceneActivities activities, IAvatarRepository avatars,
    IHubContext<RoomDirectoryHub> directory, IHubContext<SceneWebHub> hub, CommittedNotifications notifications) : Abstraction.Services.IInitialRoomSceneService
{
    /// <inheritdoc/>
    public bool TryAssign(Guid roomId, string sceneId)
    {
        if (!catalog.Entries.ContainsKey(sceneId)) return false;
        db.Add(new RoomScene { MeetingId = roomId, ExtensionId = sceneId, Generation = Guid.NewGuid() });
        return true;
    }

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
            scenes=catalog.Entries.Values.Select(e=>new { id=e.Id,name=e.Name,version=e.Version,tags=e.Tags }) };
    }
    internal async Task Select(Guid room, Guid user, string? id, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new BadHttpRequestException("请选择可用场景。",400);
        if (!catalog.Entries.ContainsKey(id)) throw new BadHttpRequestException("场景不可用。",404);
        using var tx = await db.Database.BeginTransactionAsync(ct);
        await Member(room,user,false,ct);
        if (!await db.Meetings.AnyAsync(m => m.ID == room && m.CreatorUserId == user,ct))
            throw new BadHttpRequestException("只有房主可以切换场景。",403);
        var state = await db.Set<RoomScene>().AsTracking().SingleOrDefaultAsync(r=>r.MeetingId==room,ct);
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
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        foreach (var member in agents.Keys) notifications.Member(member);
        if (previous != null && catalog.Entries.TryGetValue(previous,out var old)) catalog.Notify(old,new("exit",room,oldGeneration,null));
        if (id != null) catalog.Notify(catalog.Entries[id],new("enter",room,state.Generation,null) { Agents=agents });
        var users = await MemberAccounts(room);
        await directory.Clients.Groups(users.Select(RoomDirectoryHub.AccountGroup).ToArray()).SendAsync("roomSceneChanged", room);
    }

    private Task<Guid[]> MemberAccounts(Guid room) => db.MeetingParticipants
        .Where(m => m.MeetingId == room && m.ParticipantType == ParticipantType.Human && m.UserId.HasValue
            && m.MembershipState == MeetingMembershipState.Joined)
        .Select(m => m.UserId!.Value).Distinct().ToArrayAsync();

    internal IReadOnlyList<SceneTool> RoomTools => catalog.Chat.Tools
        .Where(t => t.Name is not ("reply" or "skip")).Select(t => t with { Name = "chat_" + t.Name }).ToArray();

    internal async Task<Guid> ChatGeneration(Guid room, Guid identity, bool agent, CancellationToken ct)
    {
        await Member(room, identity, agent, ct);
        return await db.Set<RoomScene>().Where(s => s.MeetingId == room).Select(s => s.Generation).SingleAsync(ct);
    }

    internal async Task<object> AgentTools(Guid room, Guid member, CancellationToken ct)
    {
        await Member(room,member,true,ct);
        var state=await db.Set<RoomScene>().SingleOrDefaultAsync(r=>r.MeetingId==room,ct);
        var tools=state?.ExtensionId is string id && catalog.Entries.TryGetValue(id,out var entry) ? ChatTools(entry.Extension) : [];
        return new {sceneId=state?.ExtensionId,sceneGeneration=state?.Generation,tools};
    }
    private IReadOnlyList<SceneTool> ChatTools(ISceneExtension extension)
    {
        return extension.Tools.Concat(catalog.Chat.Tools
            .Where(t => extension is ISceneMeetingDiscussion || t.Name is not ("reply" or "skip"))
            .Select(t => t.Name is "reply" or "skip" ? t : t with { Name = "chat_" + t.Name })).ToArray();
    }
    internal async Task<object> Invoke(Guid room, Guid identity, bool agent, string? id, Guid generation, string action, JsonElement input, CancellationToken ct)
    {
        // Serialize the scene check and invocation against a concurrent room switch.
        using var tx = await db.Database.BeginTransactionAsync(ct);
        var readChat = action is "chat_response_changes" or "chat_history" or "chat_historyPage" or "chat_historyMessage" or "chat_historyIndex"
            or "chat_read_message_text" or "chat_download_attachment" or "chat_attachmentLimits";
        var (extension,context,_) = await Resolve(room,identity,agent,id,generation,ct, readChat);
        if (agent && input.ValueKind != JsonValueKind.Object)
            throw new BadHttpRequestException("input 必须是对象。", 400);
        if (agent && !ChatTools(extension).Any(t=>t.Name==action)) throw new BadHttpRequestException("当前场景没有此工具。",404);
        bool chat = action.StartsWith("chat_", StringComparison.Ordinal);
        object result;
        var meetingAction = extension is ISceneMeetingDiscussion && action is "discussion" or "setDiscussion" or "reply" or "skip";
        if (chat || meetingAction)
        {
            var name = chat ? action[5..] : action;
            if (extension is not ISceneMeetingDiscussion && (name is "discussion" or "setDiscussion" or "reply" or "skip" ||
                name == "submit_staged_text" && input.TryGetProperty("destination", out var dest) && dest.GetString() == "reply"))
                throw new BadHttpRequestException("当前场景没有此操作。", 404);
            result = catalog.Chat.Invoke(context, name, input, extension as ISceneChatSendRule, extension as ISceneChatDeliveryRule,
                extension is ISceneChatDeliveryRule ? catalog.Entries.Values.First(e => ReferenceEquals(e.Extension, extension)).Id : null);
            if (chat && result is SceneTransferIntent transfer)
                result = transfer with { Operation = "chat_" + transfer.Operation };
        }
        else result = extension.Invoke(context, action, input);
        await tx.CommitAsync(ct);
        if (context.StateChanged)
        {
            var users = await MemberAccounts(room);
            var groups = users.Select(user => SceneWebHub.Group(room, generation, user)).ToArray();
            await hub.Clients.Groups(groups).SendAsync("sceneEvent", new { id = Guid.NewGuid(), name = "state.changed", payload = new { } });
        }
        return result;
    }
    private async Task<(ISceneExtension, SceneContext, long)> Resolve(Guid room, Guid identity, bool agent, string? id, Guid generation, CancellationToken ct, bool readChat = false)
    {
        var member=await Member(room,identity,agent,ct);
        var scene = await db.Set<RoomScene>().SingleOrDefaultAsync(s => s.MeetingId == room, ct);
        if (scene == null || scene.Generation != generation || (id != null && scene.ExtensionId != id))
            throw new BadHttpRequestException($"scene_changed: 当前场景为 {scene?.ExtensionId}，请调用 scene_tools 重新查询。", 409);
        var entry = scene.ExtensionId == null ? null : catalog.Entries.GetValueOrDefault(scene.ExtensionId);
        if (entry == null && !readChat)
            throw new BadHttpRequestException("当前场景不可用。", 404);
        var roster = await db.MeetingParticipants.Where(m => m.MeetingId == room)
            .Select(m => new { m.ID, m.DisplayName, m.ParticipantType, m.MembershipState, m.RemovalEpoch }).ToArrayAsync(ct);
        var agents = roster.Where(m => m.ParticipantType == ParticipantType.Agent && m.MembershipState == MeetingMembershipState.Joined)
            .ToDictionary(m => m.ID, m => m.RemovalEpoch);
        var isCreator = !agent && await db.Meetings.AnyAsync(m => m.ID == room && m.CreatorUserId == identity, ct);
        var photos = await avatars.GetMeetingAsync(room, ct);
        var members = roster.Select(m =>
        {
            var photo = photos.GetValueOrDefault(m.ID);
            return new SceneMember(m.ID, m.DisplayName, m.ParticipantType == ParticipantType.Agent ? SceneMemberType.Agent : SceneMemberType.Human)
            {
                MembershipState = m.MembershipState == MeetingMembershipState.Joined ? SceneMembershipState.Joined : SceneMembershipState.Left,
                AvatarUrl = photo?.Url,
                AvatarColorSlot = photo?.ColorSlot
            };
        }).ToArray();
        var context = new SceneContext(room, generation, member.ID, agents, isCreator)
        {
            GetMembers = () => members,
            ReadPublicMessage = messageId => catalog.Chat.ReadPublicMessage(room, messageId)
        };
        return (entry?.Extension ?? catalog.Chat, context, member.RemovalEpoch);
    }

    internal async Task<SceneBinaryResult> Transfer(Guid room, Guid user, string? id, Guid generation, string operation,
        SceneBinaryRequest request, CancellationToken ct, bool agent = false)
    {
        var (extension,context,epoch) = await Resolve(room,user,agent,id,generation,ct, operation == "chat_download");
        if (operation.StartsWith("chat_", StringComparison.Ordinal))
        {
            extension = catalog.Chat;
            operation = operation[5..];
        }
        else if (extension is ISceneMeetingDiscussion) extension = catalog.Chat;
        if (extension is not ISceneBinaryExtension binary) throw new BadHttpRequestException("场景没有二进制通道。",404);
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

    internal async Task Receive(string id, SceneDelivery delivery, CancellationToken ct)
    {
        SessionInboxEntry? inserted = null;
        using var tx=await db.Database.BeginTransactionAsync(ct);
        if (await db.Set<RoomScene>().AnyAsync(s=>s.MeetingId==delivery.Room && s.Generation==delivery.Generation && s.ExtensionId==id,ct))
        {
            var recipient=await db.MeetingParticipants.FirstOrDefaultAsync(m=>m.ID==delivery.Recipient && m.MeetingId==delivery.Room &&
                m.RemovalEpoch==delivery.Epoch && m.MembershipState==MeetingMembershipState.Joined && m.ParticipantType==ParticipantType.Agent,ct);
            if (recipient!=null && !await db.Set<SessionInboxEntry>().AnyAsync(e=>e.ID==delivery.Id,ct))
            {
                inserted = new SessionInboxEntry(delivery.Id,recipient,delivery.Purpose.ToString(),delivery.Guide) {
                    SceneGeneration=delivery.Generation,
                    SceneDataJson=delivery.SceneData?.GetRawText(),
                    ActivityRecipients=delivery.ActivityRecipients is null ? "*" : JsonSerializer.Serialize(delivery.ActivityRecipients)
                };
                db.Add(inserted);
                await db.SaveChangesAsync(ct);
            }
        }
        await tx.CommitAsync(ct);
        if (inserted != null) notifications.Member(delivery.Recipient);
        if (inserted != null && delivery.Purpose == SceneDeliveryPurpose.ActionRequired)
            await activities.Publish(delivery.Room, delivery.Generation, SceneActivities.TaskState(inserted,"pending",1));
    }
}
