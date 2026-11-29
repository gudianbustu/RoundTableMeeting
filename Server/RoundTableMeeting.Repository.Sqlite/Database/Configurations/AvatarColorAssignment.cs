using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

internal sealed class AvatarColorAssignment
{
    public Guid ParticipantId { get; set; }
    public Guid MeetingId { get; set; }
    public string Url { get; set; } = "";
    public int Slot { get; set; }
}
