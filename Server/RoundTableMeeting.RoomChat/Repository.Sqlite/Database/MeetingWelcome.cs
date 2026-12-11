using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RoundTableMeeting.RoomChat.Repository.Sqlite.Database;

public sealed class MeetingWelcome
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid Room { get; init; }
    public Guid Generation { get; init; }
    public Guid Recipient { get; init; }
    public long Epoch { get; init; }
}

public sealed class MeetingWelcomeConfiguration : IEntityTypeConfiguration<MeetingWelcome>
{
    public void Configure(EntityTypeBuilder<MeetingWelcome> builder)
    {
        builder.ToTable("MeetingWelcomes");
        builder.HasKey(w => w.Id);
        builder.HasIndex(w => w.Room);
    }
}
