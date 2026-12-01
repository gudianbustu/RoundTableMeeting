using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 Agent任务恢复 的 SQLite 表结构、字段和约束。</summary>
public sealed class AgentTaskRecoveryConfiguration : IEntityTypeConfiguration<AgentReplyTask>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<AgentReplyTask> builder)
    {
        builder.Property(x => x.StopReason).HasConversion<string>().HasMaxLength(32);
        builder.HasOne<AgentTaskDeliveryAttempt>().WithMany().HasForeignKey(x => new { x.CurrentAttemptId, x.ID, x.MeetingId })
            .HasPrincipalKey(x => new { x.ID, x.TaskId, x.MeetingId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.State, x.NextRetryAtUtc, x.TriggerSequence });
        builder.ToTable("AgentReplyTasks", table =>
        {
            table.HasCheckConstraint("CK_AgentTasks_Retry", "RetryCycle >= 0 AND AutomaticRetryCount >= 0 AND ((RetryExhausted = 0 AND StopReason IS NULL) OR (RetryExhausted = 1 AND StopReason IS NOT NULL AND StopReason IN ('AttemptsExhausted', 'PermanentFailure') AND NextRetryAtUtc IS NULL))");
            table.HasCheckConstraint("CK_AgentTasks_RetryTime", "NextRetryAtUtc IS NULL OR (State = 'Failed' AND FailedAtUtc IS NOT NULL AND NextRetryAtUtc >= FailedAtUtc)");
        });
    }
}
