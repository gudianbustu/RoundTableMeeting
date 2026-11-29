using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>头像颜色分配记录。</summary>
internal sealed class AvatarColorAssignment
{
    /// <summary>参会者标识。</summary>
    public Guid ParticipantId { get; set; }
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; set; }
    /// <summary>地址。</summary>
    public string Url { get; set; } = "";
    /// <summary>槽位。</summary>
    public int Slot { get; set; }
}
