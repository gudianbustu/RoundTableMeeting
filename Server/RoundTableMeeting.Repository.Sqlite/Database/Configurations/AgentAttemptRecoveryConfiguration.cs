using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 Agent尝试恢复 的 SQLite 表结构、字段和约束。</summary>
public sealed class AgentAttemptRecoveryConfiguration : IEntityTypeConfiguration<AgentTaskDeliveryAttempt>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<AgentTaskDeliveryAttempt> builder)
    {
        builder.Property(x => x.ConnectionGeneration).HasDefaultValue(1L);
        builder.Property(x => x.BindingVersion).HasDefaultValue(1L);
        builder.Property(x => x.ContextFormatVersion).HasMaxLength(64).HasDefaultValue("agent-context-v1");
        builder.Property(x => x.InvalidationReason).HasMaxLength(64);
        builder.Property(x => x.ReportedFailureCode).HasMaxLength(64);
        builder.Property(x => x.FailureDecision).HasConversion(
            value => value == null ? null : JsonSerializer.Serialize(value, (JsonSerializerOptions?)null),
            value => value == null ? null : JsonSerializer.Deserialize<AgentReportedFailureDecision>(value, (JsonSerializerOptions?)null));
        builder.HasAlternateKey(x => new { x.ID, x.TaskId, x.MeetingId });
        builder.HasOne<AgentTaskDeliveryAttempt>().WithMany().HasForeignKey(x => new { x.ReplacementAttemptId, x.TaskId, x.MeetingId })
            .HasPrincipalKey(x => new { x.ID, x.TaskId, x.MeetingId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.State, x.ConfirmationDeadlineUtc });
        builder.ToTable("AgentTaskDeliveryAttempts", table =>
        {
            table.HasCheckConstraint("CK_AgentAttempts_Versions", "ConnectionGeneration BETWEEN 1 AND 9007199254740991 AND BindingVersion BETWEEN 1 AND 9007199254740991 AND RetryCycle >= 0");
            table.HasCheckConstraint("CK_AgentAttempts_Confirmation", "(ConfirmedAtUtc IS NULL AND State != 'Confirmed') OR (ConfirmedAtUtc IS NOT NULL AND State IN ('Confirmed', 'Abandoned') AND ConfirmationDeadlineUtc IS NOT NULL AND ConfirmedAtUtc < ConfirmationDeadlineUtc AND ConfirmedAtUtc >= DeliveredAtUtc)");
            table.HasCheckConstraint("CK_AgentAttempts_Deadline", "ConfirmationDeadlineUtc IS NULL OR (DeliveredAtUtc IS NOT NULL AND ConfirmationDeadlineUtc > DeliveredAtUtc)");
            table.HasCheckConstraint("CK_AgentAttempts_Invalidation", "(InvalidatedAtUtc IS NULL AND InvalidationReason IS NULL AND ReplacementAttemptId IS NULL) OR (InvalidatedAtUtc IS NOT NULL AND InvalidationReason IS NOT NULL AND InvalidatedAtUtc >= CreatedAtUtc AND (ReplacementAttemptId IS NULL OR (State = 'Abandoned' AND ReplacementAttemptId != ID)))");
            table.HasCheckConstraint("CK_AgentAttempts_FailureReceipt", "(ReportedFailureCode IS NULL AND FailureDecision IS NULL) OR (ReportedFailureCode IN ('agent_transient_failure', 'agent_permanent_failure') AND FailureDecision IS NOT NULL AND json_valid(FailureDecision) AND ConfirmedAtUtc IS NOT NULL)");
        });
    }
}
