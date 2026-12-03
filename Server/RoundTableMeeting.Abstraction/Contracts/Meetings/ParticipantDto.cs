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
    /// <summary>邀请人在当前会议的昵称。</summary>
    public string? InviterDisplayName { get; init; }
    /// <summary>判断当前用户能否管理此 Agent。</summary>
    public bool CanManageAgent { get; init; }
    /// <summary>插件最近确认的参会模式。</summary>
    public string? PluginMode { get; init; }
    /// <summary>等待执行的操作。</summary>
    public string? AgentRequest { get; init; }
    /// <summary>插件上次连接时间，用于判断能否切换模式。</summary>
    public DateTimeOffset? PluginSeenAt { get; init; }
    /// <summary>头像地址。</summary>
    public string? AvatarUrl { get; init; }
    /// <summary>头像颜色槽位。</summary>
    public int? AvatarColorSlot { get; init; }
    /// <summary>成员关系状态。</summary>
    public string MembershipState { get; init; } = "joined";
}
