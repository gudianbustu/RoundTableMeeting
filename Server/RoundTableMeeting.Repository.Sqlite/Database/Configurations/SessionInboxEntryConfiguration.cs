using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>会话待办与同一会议的消息、收件身份关联。</summary>
public sealed class SessionInboxEntryConfiguration : IEntityTypeConfiguration<SessionInboxEntry>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<SessionInboxEntry> b)
    {
        b.ToTable("SessionInboxEntries");
        b.HasKey(x => x.ID);
        b.HasIndex(x => new { x.MeetingId, x.ParticipantId, x.RemovalEpoch, x.Completed });
        b.HasOne<MeetingMessage>().WithMany().HasForeignKey(x => new { x.MessageId, x.MeetingId })
            .HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<MeetingParticipant>().WithMany().HasForeignKey(x => new { x.ParticipantId, x.MeetingId })
            .HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Cascade);
    }
}
