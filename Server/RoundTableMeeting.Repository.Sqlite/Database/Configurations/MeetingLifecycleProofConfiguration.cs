using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

public sealed class MeetingLifecycleProofConfiguration : IEntityTypeConfiguration<MeetingLifecycleProof>
{
    public void Configure(EntityTypeBuilder<MeetingLifecycleProof> builder)
    {
        builder.ToTable("MeetingLifecycleProofs");
        builder.HasKey(x => x.ID);
        builder.Property(x => x.ProofHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => new { x.MeetingId, x.ProofHash }).IsUnique();
    }
}
