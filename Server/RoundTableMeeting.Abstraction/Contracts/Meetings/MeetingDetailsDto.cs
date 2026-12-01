namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

/// <summary>描述会议详情的数据。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="Name">名称。</param>
/// <param name="Description">说明。</param>
/// <param name="CreatedAt">记录已创建时间。</param>
/// <param name="CurrentParticipant">当前参会者。</param>
/// <param name="Participants">参会者列表。</param>
public sealed record MeetingDetailsDto(Guid MeetingId, string Name, string? Description, DateTimeOffset CreatedAt, ParticipantDto? CurrentParticipant, IReadOnlyList<ParticipantDto> Participants)
{
    /// <summary>是否启用自由讨论。</summary>
    public bool FreeDiscussion { get; init; }
    /// <summary>成员关系状态。</summary>
    public string MembershipState { get; init; } = "joined";
    /// <summary>权限。</summary>
    public required MeetingPermissionsDto Permissions { get; init; }
}
