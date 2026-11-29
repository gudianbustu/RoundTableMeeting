using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

public sealed class MessageAppendedEventConfiguration : IEntityTypeConfiguration<MessageAppendedEvent>
{
    public void Configure(EntityTypeBuilder<MessageAppendedEvent> builder)
    {
        builder.ToTable("MessageAppendedEvents");
        builder.HasKey(x => x.ID);
        builder.HasIndex(x => x.MessageId).IsUnique();
        builder.HasOne<Meeting>().WithMany().HasForeignKey(x => x.MeetingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MeetingMessage>().WithMany().HasForeignKey(x => new { x.MessageId, x.MeetingId, x.Sequence }).HasPrincipalKey(x => new { x.ID, x.MeetingId, x.Sequence }).OnDelete(DeleteBehavior.Restrict);
    }
}
