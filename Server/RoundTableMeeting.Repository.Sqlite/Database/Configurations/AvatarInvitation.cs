using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

internal sealed class AvatarInvitation
{
    public string Digest { get; set; } = "";
    public Guid MeetingId { get; set; }
    public string NormalizedName { get; set; } = "";
    public string Url { get; set; } = "";
    public Guid? BoundParticipantId { get; set; }
}
