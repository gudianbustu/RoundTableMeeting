using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 会议删除操作 的 SQLite 表结构、字段和约束。</summary>
public sealed class MeetingDeletionOperationConfiguration : IEntityTypeConfiguration<MeetingDeletionOperation>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<MeetingDeletionOperation> builder)
    {
        builder.ToTable("MeetingDeletionOperations");
        builder.HasKey(x => x.ID);
        builder.HasIndex(x => x.MeetingId).IsUnique();
    }
}
