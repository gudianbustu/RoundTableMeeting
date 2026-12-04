using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>按账号索引通知位置；删除来源消息时一并清除引用。</summary>
public sealed class AccountEventTargetConfiguration : IEntityTypeConfiguration<AccountEventTarget>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<AccountEventTarget> b)
    {
        b.ToTable("AccountEventTargets");
        b.HasKey(x => x.Position);
        b.HasIndex(x => x.ID).IsUnique();
        b.HasIndex(x => new { x.UserId, x.Position });
        b.HasOne<MeetingMessage>().WithMany().HasForeignKey(x => new { x.MessageId, x.MeetingId })
            .HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Cascade);
    }
}
