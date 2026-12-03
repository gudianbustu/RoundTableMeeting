using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>保存事务内的派生事件及按成员读取的顺序。</summary>
public sealed class WebEventTargetConfiguration : IEntityTypeConfiguration<WebEventTarget>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<WebEventTarget> builder)
    {
        builder.ToTable("WebEventTargets");
        builder.HasKey(x => x.Position);
        builder.Property(x => x.Position).ValueGeneratedOnAdd();
        builder.HasIndex(x => x.ID).IsUnique();
        builder.HasIndex(x => new { x.MeetingId, x.ReceiverId, x.MembershipRevision, x.Position });
        builder.HasOne<MeetingParticipant>().WithMany().HasForeignKey(x => x.ReceiverId).OnDelete(DeleteBehavior.Cascade);
    }
}
