using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 参会者可见的一条消息及其可见序号 的 SQLite 表结构、字段和约束。</summary>
public sealed class ParticipantMessageViewConfiguration : IEntityTypeConfiguration<ParticipantMessageView>
{
    /// <inheritdoc/>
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
