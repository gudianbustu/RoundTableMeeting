using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 Agent游标恢复 的 SQLite 表结构、字段和约束。</summary>
public sealed class AgentCursorRecoveryConfiguration : IEntityTypeConfiguration<AgentContextCursor>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<AgentContextCursor> builder)
    {
        builder.Property(x => x.RequiredReliabilityMode).HasMaxLength(32).HasDefaultValue("explicit_ack_v1");
        builder.HasOne<AgentConnectionSession>().WithMany().HasForeignKey(x => new { x.CurrentConnectionId, x.MeetingId, x.ParticipantId, x.ConnectionGeneration })
            .HasPrincipalKey(x => new { x.ID, x.MeetingId, x.ParticipantId, x.ConnectionGeneration }).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable("AgentContextCursors", table =>
        {
            table.HasCheckConstraint("CK_AgentCursors_Recovery", "ConnectionGeneration BETWEEN 0 AND 9007199254740991 AND (CurrentConnectionId IS NULL OR ConnectionGeneration > 0) AND FirstJoinSnapshotSequence BETWEEN 0 AND AllocatedThroughSequence AND ActivityRevision BETWEEN 0 AND 9007199254740991 AND RequiredReliabilityMode = 'explicit_ack_v1'");
        });
    }
}
