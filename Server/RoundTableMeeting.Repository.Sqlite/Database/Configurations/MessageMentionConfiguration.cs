using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 消息正文中的参会者提及 的 SQLite 表结构、字段和约束。</summary>
public sealed class MessageMentionConfiguration : IEntityTypeConfiguration<MessageMention>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<MessageMention> builder)
    {
        builder.ToTable("MessageMentions", table => table.HasCheckConstraint("CK_MessageMentions_Range", "StartOffset >= 0 AND Length > 1"));
        builder.HasKey(x => x.ID);
        builder.Property(x => x.TargetDisplayName).HasMaxLength(128).IsRequired();
        builder.HasIndex(x => new { x.MessageId, x.MeetingId, x.StartOffset, x.TargetParticipantId }).IsUnique();
        builder.HasOne<Meeting>().WithMany().HasForeignKey(x => x.MeetingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MeetingMessage>().WithMany().HasForeignKey(x => new { x.MessageId, x.MeetingId }).HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MeetingParticipant>().WithMany().HasForeignKey(x => new { x.TargetParticipantId, x.MeetingId }).HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Restrict);
    }
}
