using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.RoomChat.Domain.Entities;
namespace RoundTableMeeting.RoomChat.Repository.Sqlite.Database.Configurations;

/// <summary>配置 为参会者分配可见消息序号的计数器 的 SQLite 表结构、字段和约束。</summary>
public sealed class ParticipantMessageCounterConfiguration : IEntityTypeConfiguration<ParticipantMessageCounter>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<ParticipantMessageCounter> b)
    {
        b.ToTable("ParticipantMessageCounters", t => t.HasCheckConstraint("CK_MessageCounters_Watermark", "HighWatermark BETWEEN 0 AND 9007199254740991"));
        b.HasKey(x => x.ID); b.HasIndex(x => x.ParticipantId).IsUnique();
    }
}
