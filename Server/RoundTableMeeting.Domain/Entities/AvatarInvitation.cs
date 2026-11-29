namespace RoundTableMeeting.Domain.Entities;

/// <summary>头像邀请。</summary>
public sealed class AvatarInvitation
{
    /// <summary>摘要值。</summary>
    public string Digest { get; set; } = "";
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; set; }
    /// <summary>规范化的名称。</summary>
    public string NormalizedName { get; set; } = "";
    /// <summary>地址。</summary>
    public string Url { get; set; } = "";
    /// <summary>已绑定的参会者标识。</summary>
    public Guid? BoundParticipantId { get; set; }
}
