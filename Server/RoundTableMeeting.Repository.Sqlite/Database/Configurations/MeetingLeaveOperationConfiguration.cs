using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 参会者离会的幂等操作记录 的 SQLite 表结构、字段和约束。</summary>
public sealed class MeetingLeaveOperationConfiguration : IEntityTypeConfiguration<MeetingLeaveOperation>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<MeetingLeaveOperation> builder)
    {
        builder.ToTable("MeetingLeaveOperations");
        builder.HasKey(x => x.ID);
        builder.HasIndex(x => new { x.MeetingId, x.ParticipantId, x.OperationId }).IsUnique();
        builder.HasOne<Meeting>().WithMany().HasForeignKey(x => x.MeetingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MeetingParticipant>().WithMany().HasForeignKey(x => x.ParticipantId).OnDelete(DeleteBehavior.Restrict);
    }
}
