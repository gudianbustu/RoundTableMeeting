using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

public sealed class ParticipantMessageCounterConfiguration : IEntityTypeConfiguration<ParticipantMessageCounter>
{
    public void Configure(EntityTypeBuilder<ParticipantMessageCounter> b)
    {
        b.ToTable("ParticipantMessageCounters", t => t.HasCheckConstraint("CK_MessageCounters_Watermark", "HighWatermark BETWEEN 0 AND 9007199254740991"));
        b.HasKey(x => x.ID); b.HasIndex(x => x.ParticipantId).IsUnique();
        b.HasOne<MeetingParticipant>().WithMany().HasForeignKey(x => new { x.ParticipantId, x.MeetingId }).HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Restrict);
    }
}
