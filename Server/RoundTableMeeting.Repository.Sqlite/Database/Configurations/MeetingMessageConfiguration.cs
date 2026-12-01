using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 会议消息 的 SQLite 表结构、字段和约束。</summary>
public sealed class MeetingMessageConfiguration : IEntityTypeConfiguration<MeetingMessage>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<MeetingMessage> builder)
    {
        builder.ToTable("MeetingMessages", table =>
        {
            table.HasCheckConstraint("CK_MeetingMessages_Sequence", "Sequence BETWEEN 1 AND 9007199254740991");
            table.HasCheckConstraint("CK_MeetingMessages_AuthorKind", "AuthorKind IN ('Human', 'Agent', 'System')");
            table.HasCheckConstraint("CK_MeetingMessages_AuthorParticipant", "(AuthorKind = 'System' AND AuthorParticipantId IS NULL) OR (AuthorKind IN ('Human', 'Agent') AND AuthorParticipantId IS NOT NULL)");
        });
        builder.HasKey(x => x.ID);
        builder.Property(x => x.AuthorKind).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.AuthorDisplayName).HasMaxLength(128).IsRequired();
        builder.Property(x => x.Content).IsRequired();
        builder.Property(x => x.Visibility).HasMaxLength(16).HasDefaultValue("public").IsRequired();
        builder.Property(x => x.PayloadFingerprint).HasMaxLength(64).HasDefaultValue("").IsRequired();
        builder.HasIndex(x => new { x.RecipientParticipantId, x.MeetingId });
        builder.HasIndex(x => new { x.ReplyToMessageId, x.MeetingId });
        builder.Property(x => x.Sequence).IsRequired();
        builder.Property(x => x.ClientSubmissionId).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.HasIndex(x => new { x.MeetingId, x.Sequence }).IsUnique();
        builder.HasIndex(x => new { x.MeetingId, x.AuthorParticipantId, x.ClientSubmissionId }).IsUnique().HasFilter("AuthorParticipantId IS NOT NULL");
        builder.HasIndex(x => new { x.MeetingId, x.AuthorKind, x.ClientSubmissionId }).IsUnique().HasFilter("AuthorKind = 'System'");
        builder.HasOne<Meeting>().WithMany().HasForeignKey(x => x.MeetingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MeetingParticipant>().WithMany().HasForeignKey(x => new { x.AuthorParticipantId, x.MeetingId }).HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Restrict);
    }
}
