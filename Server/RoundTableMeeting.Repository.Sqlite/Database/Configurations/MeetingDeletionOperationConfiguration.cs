using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

public sealed class MeetingDeletionOperationConfiguration : IEntityTypeConfiguration<MeetingDeletionOperation>
{
    public void Configure(EntityTypeBuilder<MeetingDeletionOperation> builder)
    {
        builder.ToTable("MeetingDeletionOperations");
        builder.HasKey(x => x.ID);
        builder.HasIndex(x => x.MeetingId).IsUnique();
    }
}
