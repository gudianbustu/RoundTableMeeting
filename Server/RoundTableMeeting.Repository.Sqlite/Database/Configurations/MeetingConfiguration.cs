using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 会议 的 SQLite 表结构、字段和约束。</summary>
public sealed class MeetingConfiguration : IEntityTypeConfiguration<Meeting>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<Meeting> builder)
    {
        builder.ToTable("Meetings", table => table.HasCheckConstraint("CK_Meetings_LifecycleState", "LifecycleState IN ('Active', 'Deleting')"));
        builder.HasKey(x => x.ID);
        builder.Property(x => x.Name).HasMaxLength(128).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(2000);
        builder.Property(x => x.MeetingCode).IsRequired();
        builder.Property(x => x.LifecycleState).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.HasIndex(x => x.MeetingCode).IsUnique();
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.CreatorUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
