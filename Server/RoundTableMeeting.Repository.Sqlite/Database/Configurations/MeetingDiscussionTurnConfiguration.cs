using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 消息在自由讨论中的话题和轮次归属 的 SQLite 表结构、字段和约束。</summary>
public sealed class MeetingDiscussionTurnConfiguration : IEntityTypeConfiguration<MeetingDiscussionTurn>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<MeetingDiscussionTurn> builder)
    {
        builder.ToTable("MeetingDiscussionTurns");
        builder.HasKey(t => t.ID);
        builder.HasOne<MeetingMessage>().WithMany().HasForeignKey(t => t.ID).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(t => new { t.MeetingId, t.Sequence });
        builder.HasIndex(t => new { t.TopicId, t.Optional });
    }
}
