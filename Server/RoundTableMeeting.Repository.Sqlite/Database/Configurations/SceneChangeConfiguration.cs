using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>按房间和提交顺序读取未交接的通知。</summary>
public sealed class SceneChangeConfiguration : IEntityTypeConfiguration<SceneChange>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<SceneChange> builder)
    {
        builder.ToTable("SceneChanges");
        builder.HasKey(change => change.Position);
        builder.HasIndex(change => new { change.Room, change.Position });
    }
}
