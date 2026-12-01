namespace RoundTableMeeting.Domain.Entities;

/// <summary>头像颜色分配记录。</summary>
public sealed class AvatarColorAssignment
{
    /// <summary>参会者标识。</summary>
    public Guid ParticipantId { get; private set; }
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>地址。</summary>
    public string Url { get; private set; } = "";
    /// <summary>槽位。</summary>
    public int Slot { get; private set; }

    /// <summary>为从未使用该头像的参会者预留下一个颜色槽位，切回旧头像时保留原分配。</summary>
    /// <param name="member">选择头像的参会者。</param>
    /// <param name="url">所选头像地址。</param>
    /// <param name="assignments">此会议中该头像已有的全部颜色分配。</param>
    /// <returns>需要新增的分配；已分配时返回空值。</returns>
    public static AvatarColorAssignment? Allocate(MeetingParticipant member, string url, IReadOnlyList<AvatarColorAssignment> assignments)
    {
        if (assignments.Any(a => a.ParticipantId == member.ID)) return null;
        return new AvatarColorAssignment
        {
            MeetingId = member.MeetingId, ParticipantId = member.ID, Url = url,
            Slot = assignments.Count == 0 ? 0 : checked(assignments.Max(a => a.Slot) + 1)
        };
    }
}
