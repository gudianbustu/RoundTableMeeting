using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.Scenes;

/// <summary>转发已提交的房间变化，删房通知所有已加载的扩展。</summary>
/// <param name="roster">场景成员名单变更通知。</param>
/// <param name="catalog">本机扩展目录。</param>
internal sealed class SceneRoomChanges(SceneCatalog catalog, SceneRosterNotifications roster) : IRoomChangeListener
{
    /// <inheritdoc/>
    public void Changed(string kind, Guid room, Guid? member, string? extensionId, Guid generation,long? agentEpoch)
    {
        if (kind is "memberJoined" or "memberLeft") _ = roster.PublishAsync(room);
        var notice=new Scene.Sdk.SceneNotice(kind,room,generation,member);
        if (member is Guid recipient && agentEpoch is long epoch)
            notice=notice with { Agents = new Dictionary<Guid,long> { [recipient]=epoch } };
        if (kind=="roomDeleted")
        {
            catalog.Chat.Notify(notice);
            foreach (var entry in catalog.Entries.Values) catalog.Notify(entry,notice);
        }
        else if (extensionId!=null && catalog.Entries.TryGetValue(extensionId,out var entry)) catalog.Notify(entry,notice);
    }
}
