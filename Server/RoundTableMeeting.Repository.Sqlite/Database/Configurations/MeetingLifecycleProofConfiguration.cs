using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 用于查询会议生命周期的凭据 的 SQLite 表结构、字段和约束。</summary>
public sealed class MeetingLifecycleProofConfiguration : IEntityTypeConfiguration<MeetingLifecycleProof>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<MeetingLifecycleProof> builder)
    {
        builder.ToTable("MeetingLifecycleProofs");
        builder.HasKey(x => x.ID);
        builder.Property(x => x.ProofHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => new { x.MeetingId, x.ProofHash }).IsUnique();
    }
}
