using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 会议附件 的 SQLite 表结构、字段和约束。</summary>
public sealed class MeetingAttachmentConfiguration : IEntityTypeConfiguration<MeetingAttachment>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<MeetingAttachment> b)
    {
        b.ToTable("MeetingAttachments", t => {
            t.HasCheckConstraint("CK_Attachments_State", "(State = 'staged' AND MessageId IS NULL) OR (State = 'attached' AND MessageId IS NOT NULL)");
            t.HasCheckConstraint("CK_Attachments_Size", "SizeBytes >= 0");
        });
        b.HasKey(x => x.ID);
        b.Property(x => x.OriginalName).HasMaxLength(512).IsRequired();
        b.Property(x => x.MediaType).HasMaxLength(256).IsRequired();
        b.Property(x => x.StorageKey).HasMaxLength(32).IsRequired();
        b.Property(x => x.ContentHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.StorageKey).IsUnique();
        b.HasIndex(x => new { x.MeetingId, x.UploaderParticipantId, x.UploadRequestId }).IsUnique();
        b.HasOne<MeetingParticipant>().WithMany().HasForeignKey(x => new { x.UploaderParticipantId, x.MeetingId }).HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MeetingMessage>().WithMany().HasForeignKey(x => new { x.MessageId, x.MeetingId }).HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Restrict);
    }
}
