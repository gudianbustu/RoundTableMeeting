namespace RoundTableMeeting.Abstraction.Contracts.Meetings;
/// <summary>描述会议列表条目的数据。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="Name">名称。</param>
/// <param name="MyDisplayName">当前用户的显示名。</param>
/// <param name="IsCreator">是否为创建者。</param>
/// <param name="JoinedAt">已加入会议时间。</param>
public sealed record MeetingListItemDto(Guid MeetingId, string Name, string MyDisplayName, bool IsCreator, DateTimeOffset JoinedAt)
{
    /// <summary>成员关系状态。</summary>
    public string MembershipState { get; init; } = "joined";
    /// <summary>当前成员尚待处理的事项数。</summary>
    public int TaskCount { get; init; }
    /// <summary>权限。</summary>
    public MeetingPermissionsDto? Permissions { get; init; }
}
