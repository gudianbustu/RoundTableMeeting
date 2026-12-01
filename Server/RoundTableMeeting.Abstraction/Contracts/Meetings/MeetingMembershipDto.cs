namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

/// <summary>描述会议成员关系的数据。</summary>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="MembershipState">成员关系状态。</param>
/// <param name="VisibleThroughSequence">成员可见的最后序号。</param>
/// <param name="MembershipRevision">成员关系修订号。</param>
public sealed record MeetingMembershipDto(Guid ParticipantId, string MembershipState, long? VisibleThroughSequence, long MembershipRevision);
