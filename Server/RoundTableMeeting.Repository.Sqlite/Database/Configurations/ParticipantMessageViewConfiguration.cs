using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

public sealed class ParticipantMessageViewConfiguration : IEntityTypeConfiguration<ParticipantMessageView>
{
    public void Configure(EntityTypeBuilder<ParticipantMessageView> b)
    {
        b.ToTable("ParticipantMessageViews", t => t.HasCheckConstraint("CK_MessageViews_Sequence", "Sequence BETWEEN 1 AND 9007199254740991"));
        b.HasKey(x => x.ID);
        b.HasIndex(x => new { x.ParticipantId, x.Sequence }).IsUnique();
        b.HasIndex(x => new { x.ParticipantId, x.MessageId }).IsUnique();
        b.HasOne<MeetingParticipant>().WithMany().HasForeignKey(x => new { x.ParticipantId, x.MeetingId }).HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MeetingMessage>().WithMany().HasForeignKey(x => new { x.MessageId, x.MeetingId }).HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Restrict);
    }
}
