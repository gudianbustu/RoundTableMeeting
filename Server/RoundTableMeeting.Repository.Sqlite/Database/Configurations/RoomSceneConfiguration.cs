using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>房间场景独立于身份与业务数据。</summary>
public sealed class RoomSceneConfiguration : IEntityTypeConfiguration<RoomScene>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<RoomScene> builder)
    {
        builder.ToTable("RoomScenes");
        builder.HasKey(x => x.MeetingId);
        builder.HasOne<Meeting>().WithMany().HasForeignKey(x => x.MeetingId).OnDelete(DeleteBehavior.Cascade);
    }
}
