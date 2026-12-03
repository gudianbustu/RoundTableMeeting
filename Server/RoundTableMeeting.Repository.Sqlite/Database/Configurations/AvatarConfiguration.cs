using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 头像 的 SQLite 表结构、字段和约束。</summary>
internal sealed class AvatarConfiguration : IEntityTypeConfiguration<AvatarAsset>, IEntityTypeConfiguration<AvatarSelection>, IEntityTypeConfiguration<AvatarColorAssignment>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<AvatarAsset> b)
    {
        b.ToTable("AvatarAssets").HasKey(x => x.Id);
        b.HasIndex(x => x.OwnerId);
    }

    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<AvatarSelection> b)
    {
        b.ToTable("AvatarSelections").HasKey(x => new { x.OwnerId, x.IsAccount });
    }

    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<AvatarColorAssignment> b)
    {
        b.ToTable("AvatarColorAssignments").HasKey(x => new { x.ParticipantId, x.Url });
        b.HasIndex(x => new { x.MeetingId, x.Url, x.Slot }).IsUnique();
        b.HasOne<Domain.Entities.MeetingParticipant>().WithMany().HasForeignKey(x => x.ParticipantId).OnDelete(DeleteBehavior.Cascade);
    }

}
