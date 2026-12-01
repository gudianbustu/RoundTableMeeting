using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 Agent恢复操作 的 SQLite 表结构、字段和约束。</summary>
public sealed class AgentRecoveryOperationConfiguration : IEntityTypeConfiguration<AgentRecoveryOperation>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<AgentRecoveryOperation> builder)
    {
        builder.ToTable("AgentRecoveryOperations", table =>
        {
            table.HasCheckConstraint("CK_AgentOperations_Scope", "(OperationKind = 'Join' AND NormalizedDisplayName IS NOT NULL AND ConnectionSessionId IS NULL AND TaskId IS NULL AND ResultConnectionId IS NOT NULL AND ResultRetryCycle IS NULL) OR (OperationKind = 'Resume' AND NormalizedDisplayName IS NULL AND ConnectionSessionId IS NOT NULL AND ResultConnectionId IS NOT NULL AND ConnectionSessionId = ResultConnectionId AND TaskId IS NULL AND ResultRetryCycle IS NULL) OR (OperationKind = 'Retry' AND NormalizedDisplayName IS NULL AND ConnectionSessionId IS NULL AND TaskId IS NOT NULL AND ResultConnectionId IS NULL AND ResultRetryCycle IS NOT NULL AND ResultRetryCycle >= 1)");
            table.HasCheckConstraint("CK_AgentOperations_Result", "(OperationKind IN ('Join', 'Resume') AND ResultConnectionGeneration IS NOT NULL AND ResultBindingVersion IS NOT NULL AND ResultConnectionGeneration BETWEEN 1 AND 9007199254740991 AND ResultBindingVersion BETWEEN 1 AND 9007199254740991 AND TargetTransportBinding IS NOT NULL) OR (OperationKind = 'Retry' AND ResultConnectionGeneration IS NULL AND ResultBindingVersion IS NULL AND TargetTransportBinding IS NULL)");
            table.HasCheckConstraint("CK_AgentOperations_Fingerprint", "length(RequestFingerprint) = 64 AND RequestFingerprint NOT GLOB '*[^0-9A-Fa-f]*'");
        });
        builder.HasKey(x => x.ID);
        builder.Property(x => x.OperationKind).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.RequestFingerprint).HasMaxLength(64).IsRequired();
        builder.Property(x => x.NormalizedDisplayName).HasMaxLength(128);
        builder.Property(x => x.TargetTransportBinding).HasMaxLength(128);
        builder.HasOne<MeetingParticipant>().WithMany().HasForeignKey(x => new { x.ParticipantId, x.MeetingId })
            .HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AgentConnectionSession>().WithMany().HasForeignKey(x => new { x.ResultConnectionId, x.MeetingId, x.ParticipantId, x.ResultConnectionGeneration })
            .HasPrincipalKey(x => new { x.ID, x.MeetingId, x.ParticipantId, x.ConnectionGeneration }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AgentReplyTask>().WithMany().HasForeignKey(x => new { x.TaskId, x.MeetingId })
            .HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.MeetingId, x.NormalizedDisplayName, x.OperationId }).IsUnique().HasFilter("OperationKind = 'Join'");
        builder.HasIndex(x => new { x.MeetingId, x.ConnectionSessionId, x.OperationId }).IsUnique().HasFilter("OperationKind = 'Resume'");
        builder.HasIndex(x => new { x.MeetingId, x.ParticipantId, x.TaskId, x.OperationId }).IsUnique().HasFilter("OperationKind = 'Retry'");
    }
}
