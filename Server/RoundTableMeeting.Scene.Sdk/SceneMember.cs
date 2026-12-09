namespace RoundTableMeeting.Scene.Sdk;

/// <summary>场景动作所在房间的一位参会成员。</summary>
/// <param name="ParticipantId">本场成员标识。</param>
/// <param name="DisplayName">当前会议昵称。</param>
/// <param name="Type">成员类型。</param>
public sealed record SceneMember(Guid ParticipantId, string DisplayName, SceneMemberType Type)
{
    /// <summary>该成员与房间的关系。</summary>
    public SceneMembershipState MembershipState { get; init; }
    /// <summary>成员选择的头像地址。</summary>
    public string? AvatarUrl { get; init; }
    /// <summary>宿主在本房间为此成员与头像分配的颜色槽位。</summary>
    public int? AvatarColorSlot { get; init; }
}
