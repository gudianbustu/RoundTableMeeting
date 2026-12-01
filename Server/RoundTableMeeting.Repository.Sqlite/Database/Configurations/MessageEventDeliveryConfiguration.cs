using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 消息事件向指定消费者投递的状态 的 SQLite 表结构、字段和约束。</summary>
public sealed class MessageEventDeliveryConfiguration : IEntityTypeConfiguration<MessageEventDelivery>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<MessageEventDelivery> builder)
    {
        builder.ToTable("MessageEventDeliveries", table => table.HasCheckConstraint("CK_MessageEventDeliveries_State", "State IN ('Pending', 'Leased', 'Completed', 'Suspended')"));
        builder.HasKey(x => x.ID);
        builder.Property(x => x.ConsumerName).HasMaxLength(128).IsRequired();
        builder.Property(x => x.State).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.HasIndex(x => new { x.EventId, x.ConsumerName }).IsUnique();
        builder.HasOne<MessageAppendedEvent>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
    }
}
