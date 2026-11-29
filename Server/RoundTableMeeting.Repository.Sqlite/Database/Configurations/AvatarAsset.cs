using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

internal sealed class AvatarAsset
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public Guid? OwnerId { get; set; }
    public byte[] Png { get; set; } = [];
}
