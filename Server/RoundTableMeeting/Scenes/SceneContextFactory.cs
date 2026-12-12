using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.Scenes;

/// <summary>按需装载一次场景动作中的授权成员视图。</summary>
/// <param name="db">核心数据库。</param>
/// <param name="avatars">房间头像与颜色。</param>
/// <param name="catalog">提供公共消息读取能力的场景目录。</param>
internal sealed class SceneContextFactory(RoundTableMeetingDbContext db, IAvatarRepository avatars, SceneCatalog catalog)
{
    internal SceneContext Create(Guid room, Guid generation, Guid actor, bool creator)
    {
        var roster = new Lazy<RosterEntry[]>(() => db.MeetingParticipants.Where(member => member.MeetingId == room)
            .Select(member => new RosterEntry(member.ID, member.DisplayName, member.ParticipantType,
                member.MembershipState, member.RemovalEpoch)).ToArray());
        var agents = new Lazy<IReadOnlyDictionary<Guid, long>>(() => roster.Value
            .Where(member => member.Type == ParticipantType.Agent && member.State == MeetingMembershipState.Joined)
            .ToDictionary(member => member.Id, member => member.Epoch));
        var members = new Lazy<SceneMember[]>(() =>
        {
            var photos = avatars.GetMeeting(room);
            return roster.Value.Select(member =>
            {
                var photo = photos.GetValueOrDefault(member.Id);
                return new SceneMember(member.Id, member.Name, member.Type == ParticipantType.Agent ? SceneMemberType.Agent : SceneMemberType.Human)
                {
                    MembershipState = member.State == MeetingMembershipState.Joined ? SceneMembershipState.Joined : SceneMembershipState.Left,
                    AvatarUrl = photo?.Url,
                    AvatarColorSlot = photo?.ColorSlot
                };
            }).ToArray();
        });
        return new SceneContext(room, generation, actor, () => agents.Value, creator)
        {
            GetMembers = () => members.Value,
            ReadPublicMessage = message => catalog.Chat.ReadPublicMessage(room, message)
        };
    }

    private sealed record RosterEntry(Guid Id, string Name, ParticipantType Type, MeetingMembershipState State, long Epoch);
}
