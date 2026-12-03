using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

/// <summary>创建身份或正式重入时与成员状态一并提交的入会事实。</summary>
public sealed class MeetingJoinFact : BaseEntity
{
    /// <summary>成员加入的会议。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>本场持久的成员标识。</summary>
    public Guid ParticipantId { get; private set; }
    /// <summary>本次入会后的成员关系修订号。</summary>
    public long MembershipRevision { get; private set; }

    /// <summary>为已处于在会状态的成员建立事实；同一成员修订号只能落库一次。</summary>
    /// <param name="participant">刚取得或恢复本场资格的成员。</param>
    /// <returns>供本次入会投递引用的业务事实。</returns>
    public static MeetingJoinFact Create(MeetingParticipant participant)
    {
        if (participant.MembershipState != MeetingMembershipState.Joined)
            throw new InvalidOperationException("成员必须已在会。");
        return new() { MeetingId = participant.MeetingId, ParticipantId = participant.ID, MembershipRevision = participant.MembershipRevision };
    }
}
