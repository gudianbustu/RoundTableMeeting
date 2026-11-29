using RoundTableMeeting.Abstraction.Enums;
namespace RoundTableMeeting.Abstraction.Contracts.Meetings;
/// <summary>描述参会者的数据。</summary>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="DisplayName">显示名。</param>
/// <param name="Type">类型。</param>
/// <param name="IsCurrentUser">是否为当前用户。</param>
/// <param name="IsCreator">是否为创建者。</param>
/// <param name="JoinedAt">已加入会议时间。</param>
public sealed record ParticipantDto(Guid ParticipantId, string DisplayName, ParticipantKind Type, bool IsCurrentUser, bool IsCreator, DateTimeOffset JoinedAt)
{
    /// <summary>头像地址。</summary>
    public string? AvatarUrl { get; init; }
    /// <summary>头像颜色槽位。</summary>
    public int? AvatarColorSlot { get; init; }
    /// <summary>成员关系状态。</summary>
    public string MembershipState { get; init; } = "joined";
}
