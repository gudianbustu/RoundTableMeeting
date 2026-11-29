using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

internal sealed class AvatarSelection
{
    public Guid OwnerId { get; set; }
    public bool IsAccount { get; set; }
    public string Url { get; set; } = "";
}
