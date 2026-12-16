using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.Scenes;

/// <summary>在核心事务内记录场景与成员生命周期。</summary>
/// <param name="db">业务操作使用的核心数据库。</param>
/// <param name="catalog">本机已安装的场景。</param>
internal sealed class SceneLifecycle(RoundTableMeetingDbContext db, SceneCatalog catalog) : IRoomChangeWriter, IInitialRoomSceneService
{
    /// <inheritdoc/>
    public IDisposable? TryEnterCreation() => catalog.Admission.TryEnter();

    /// <inheritdoc/>
    public bool TryAssign(Guid roomId, string sceneId)
    {
        var key = sceneId;
        sceneId = key.Split('@')[0];
        if (!catalog.Entries.ContainsKey(sceneId) || catalog.SelectionKey(sceneId) != key) return false;
        var scene = new RoomScene { MeetingId = roomId, ExtensionId = sceneId, Generation = Guid.NewGuid() };
        db.Add(scene);
        Enqueue(sceneId, new("enter", roomId, scene.Generation, null));
        return true;
    }

    /// <inheritdoc/>
    public async Task MembershipAsync(MeetingParticipant member, CancellationToken ct)
    {
        var joined = member.MembershipState == MeetingMembershipState.Joined;
        if (joined) db.Add(MeetingJoinFact.Create(member));
        var room = member.MeetingId;
        var scene = db.Set<RoomScene>().Local.FirstOrDefault(state => state.MeetingId == room)
            ?? await db.Set<RoomScene>().SingleOrDefaultAsync(state => state.MeetingId == room, ct);
        if (scene?.ExtensionId is not string id) return;
        var notice = new SceneNotice(joined ? "memberJoined" : "memberLeft", room, scene.Generation, member.ID);
        if (member.ParticipantType == ParticipantType.Agent)
            notice = notice with { Agents = new Dictionary<Guid, long> { [member.ID] = member.RemovalEpoch } };
        Enqueue(id, notice);
    }

    /// <inheritdoc/>
    public void Deleted(Guid room)
    {
        var notice = new SceneNotice("roomDeleted", room, Guid.Empty, null);
        Add(null, notice);
        foreach (var id in catalog.Entries.Keys) Add(id, notice);
    }

    internal void Enqueue(string id, SceneNotice notice)
    {
        Add(id, notice);
        if (notice.Kind is "enter" or "memberJoined" && notice.Agents.Count != 0 &&
            RoomChat.Extension.MeetingScene.UsesDiscussion(catalog.Entries.GetValueOrDefault(id)?.Extension))
            Add(null, notice);
    }

    private void Add(string? id, SceneNotice notice) =>
        db.SceneChanges.Add(new() { Room = notice.Room, ExtensionId = id, Payload = JsonSerializer.Serialize(notice) });
}
