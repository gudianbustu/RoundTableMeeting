using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 消息追加成功后持久化的事件 的 SQLite 表结构、字段和约束。</summary>
public sealed class MessageAppendedEventConfiguration : IEntityTypeConfiguration<MessageAppendedEvent>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<MessageAppendedEvent> builder)
    {
        builder.ToTable("MessageAppendedEvents");
        builder.HasKey(x => x.ID);
        builder.HasIndex(x => x.MessageId).IsUnique();
        builder.HasOne<Meeting>().WithMany().HasForeignKey(x => x.MeetingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MeetingMessage>().WithMany().HasForeignKey(x => new { x.MessageId, x.MeetingId, x.Sequence }).HasPrincipalKey(x => new { x.ID, x.MeetingId, x.Sequence }).OnDelete(DeleteBehavior.Restrict);
    }
}
