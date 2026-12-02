namespace RoundTableMeeting.Application.Avatars;

/// <summary>由签发站点核准的会议、成员名和头像。</summary>
/// <param name="MeetingCode">会议码。</param>
/// <param name="DisplayName">成员名称。</param>
/// <param name="AvatarUrl">选定头像地址。</param>
public sealed record AgentInvitation(Guid MeetingCode, string DisplayName, string AvatarUrl);
