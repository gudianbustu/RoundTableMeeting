namespace RoundTableMeeting.Application.Avatars;

/// <summary>由签发站点核准的会议、成员名和头像。</summary>
/// <param name="MeetingCode">会议码。</param>
/// <param name="DisplayName">成员名称。</param>
/// <param name="AvatarUrl">选定头像地址。</param>
    /// <param name="InviterUserId">签发邀请的账号。</param>
public sealed record AgentInvitation(Guid MeetingCode, string DisplayName, string AvatarUrl, Guid InviterUserId)
{
    /// <summary>顶替邀请绑定的原成员。</summary>
    public Guid? SeatId { get; init; }
    /// <summary>签发时的位置代次。</summary>
    public long? SeatEpoch { get; init; }
}
