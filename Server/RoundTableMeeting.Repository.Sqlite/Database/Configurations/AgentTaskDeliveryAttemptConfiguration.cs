using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 一次 Agent 任务投递的持久化记录 的 SQLite 表结构、字段和约束。</summary>
public sealed class AgentTaskDeliveryAttemptConfiguration : IEntityTypeConfiguration<AgentTaskDeliveryAttempt>
{
	/// <inheritdoc/>
	public void Configure(EntityTypeBuilder<AgentTaskDeliveryAttempt> builder)
	{
		builder.ToTable("AgentTaskDeliveryAttempts", delegate(TableBuilder<AgentTaskDeliveryAttempt> table)
		{
			table.HasCheckConstraint("CK_AgentTaskDeliveryAttempts_State", "State IN ('Prepared', 'Delivered', 'Abandoned', 'Confirmed')");
			table.HasCheckConstraint("CK_AgentTaskDeliveryAttempts_CandidateRange", "CandidateFirstSequence BETWEEN 1 AND 9007199254740991 AND CandidateFirstSequence <= CandidateLastSequence AND CandidateLastSequence <= 9007199254740991");
			table.HasCheckConstraint("CK_AgentTaskDeliveryAttempts_CharacterCounts", "DeclaredContextCharacterLimit > 0 AND DeliveredCharacterCount >= 0 AND TruncatedMessageCount >= 0 AND ((Truncated = 0 AND TruncatedMessageCount = 0) OR (Truncated = 1 AND TruncatedMessageCount > 0)) AND ((OverLimit = 0 AND DeliveredCharacterCount <= DeclaredContextCharacterLimit) OR (OverLimit = 1 AND DeliveredCharacterCount > DeclaredContextCharacterLimit))");
			table.HasCheckConstraint("CK_AgentTaskDeliveryAttempts_DeliveredRange", "(State = 'Prepared' AND DeliveredFirstSequence IS NULL AND DeliveredLastSequence IS NULL AND DeliveredAtUtc IS NULL) OR (State IN ('Delivered', 'Confirmed') AND DeliveredFirstSequence BETWEEN CandidateFirstSequence AND CandidateLastSequence AND DeliveredLastSequence BETWEEN DeliveredFirstSequence AND CandidateLastSequence AND DeliveredAtUtc IS NOT NULL) OR (State = 'Abandoned' AND ((DeliveredFirstSequence IS NULL AND DeliveredLastSequence IS NULL AND DeliveredAtUtc IS NULL) OR (DeliveredFirstSequence BETWEEN CandidateFirstSequence AND CandidateLastSequence AND DeliveredLastSequence BETWEEN DeliveredFirstSequence AND CandidateLastSequence AND DeliveredAtUtc IS NOT NULL)))");
		});
		builder.HasKey((AgentTaskDeliveryAttempt x) => x.ID);
		builder.Property((AgentTaskDeliveryAttempt x) => x.State).HasConversion<string>().HasMaxLength(16)
			.IsRequired();
		builder.Property((AgentTaskDeliveryAttempt x) => x.CandidateFirstSequence).IsRequired();
		builder.Property((AgentTaskDeliveryAttempt x) => x.CandidateLastSequence).IsRequired();
		builder.Property((AgentTaskDeliveryAttempt x) => x.DeclaredContextCharacterLimit).IsRequired();
		builder.Property((AgentTaskDeliveryAttempt x) => x.DeliveredCharacterCount).IsRequired();
		builder.Property((AgentTaskDeliveryAttempt x) => x.Truncated).IsRequired();
		builder.Property((AgentTaskDeliveryAttempt x) => x.OverLimit).IsRequired();
		builder.Property((AgentTaskDeliveryAttempt x) => x.TruncatedMessageCount).IsRequired();
		builder.Property((AgentTaskDeliveryAttempt x) => x.CreatedAtUtc).IsRequired();
		builder.HasOne<Meeting>().WithMany().HasForeignKey((AgentTaskDeliveryAttempt x) => x.MeetingId)
			.OnDelete(DeleteBehavior.Restrict);
		builder.HasOne<AgentReplyTask>().WithMany().HasForeignKey((AgentTaskDeliveryAttempt x) => new { x.TaskId, x.MeetingId })
			.HasPrincipalKey((AgentReplyTask x) => new { x.ID, x.MeetingId })
			.OnDelete(DeleteBehavior.Restrict);
		builder.HasOne<AgentConnectionSession>().WithMany().HasForeignKey((AgentTaskDeliveryAttempt x) => new { x.ConnectionSessionId, x.MeetingId })
			.HasPrincipalKey((AgentConnectionSession x) => new { x.ID, x.MeetingId })
			.OnDelete(DeleteBehavior.Restrict);
		builder.HasIndex((AgentTaskDeliveryAttempt x) => new { x.TaskId, x.ID }).IsUnique();
		builder.HasIndex((AgentTaskDeliveryAttempt x) => new { x.MeetingId, x.ConnectionSessionId, x.State });
	}
}
