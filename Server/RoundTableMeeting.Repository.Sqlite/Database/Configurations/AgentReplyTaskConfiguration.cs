using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 Agent回复任务 的 SQLite 表结构、字段和约束。</summary>
public sealed class AgentReplyTaskConfiguration : IEntityTypeConfiguration<AgentReplyTask>
{
	/// <inheritdoc/>
	public void Configure(EntityTypeBuilder<AgentReplyTask> builder)
	{
		builder.ToTable("AgentReplyTasks", delegate(TableBuilder<AgentReplyTask> table)
		{
			table.HasCheckConstraint("CK_AgentReplyTasks_State", "State IN ('Queued', 'Delivered', 'Processing', 'Replied', 'Failed', 'Cancelled')");
			table.HasCheckConstraint("CK_AgentReplyTasks_CandidateRange", "CandidateFromSequenceExclusive BETWEEN 0 AND 9007199254740990 AND CandidateFromSequenceExclusive < CandidateToSequenceInclusive AND CandidateToSequenceInclusive = TriggerSequence AND TriggerSequence BETWEEN 1 AND 9007199254740991");
			table.HasCheckConstraint("CK_AgentReplyTasks_Source", "SourceAuthorKind IN ('Human', 'Agent') AND SourceParticipantId IS NOT NULL");
			table.HasCheckConstraint("CK_AgentReplyTasks_Timestamps", "(State != 'Delivered' OR DeliveredAtUtc IS NOT NULL) AND (State != 'Processing' OR ProcessingAtUtc IS NOT NULL) AND (State != 'Replied' OR (RepliedAtUtc IS NOT NULL AND ReplyMessageId IS NOT NULL)) AND (State != 'Failed' OR (FailedAtUtc IS NOT NULL AND FailureCode IS NOT NULL)) AND (State != 'Cancelled' OR CancelledAtUtc IS NOT NULL)");
		});
		builder.HasKey((AgentReplyTask x) => x.ID);
		builder.HasAlternateKey((AgentReplyTask x) => new { x.ID, x.MeetingId });
		builder.Property((AgentReplyTask x) => x.SourceAuthorKind).HasConversion<string>().HasMaxLength(16)
			.IsRequired();
		builder.Property((AgentReplyTask x) => x.State).HasConversion<string>().HasMaxLength(16)
			.IsRequired();
		builder.Property((AgentReplyTask x) => x.FailureCode).HasMaxLength(128);
		builder.Property((AgentReplyTask x) => x.TriggerSequence).IsRequired();
		builder.Property((AgentReplyTask x) => x.CandidateFromSequenceExclusive).IsRequired();
		builder.Property((AgentReplyTask x) => x.CandidateToSequenceInclusive).IsRequired();
		builder.Property((AgentReplyTask x) => x.ReplyIdempotencyKey).IsRequired();
		builder.Property((AgentReplyTask x) => x.CreatedAtUtc).IsRequired();
		builder.HasOne<Meeting>().WithMany().HasForeignKey((AgentReplyTask x) => x.MeetingId)
			.OnDelete(DeleteBehavior.Restrict);
		builder.HasOne<MeetingParticipant>().WithMany().HasForeignKey((AgentReplyTask x) => new { x.AgentParticipantId, x.MeetingId })
			.HasPrincipalKey((MeetingParticipant x) => new { x.ID, x.MeetingId })
			.OnDelete(DeleteBehavior.Restrict);
		builder.HasOne<MeetingMessage>().WithMany().HasForeignKey((AgentReplyTask x) => new { x.TriggerMessageId, x.MeetingId, x.TriggerSequence })
			.HasPrincipalKey((MeetingMessage x) => new { x.ID, x.MeetingId, x.Sequence })
			.OnDelete(DeleteBehavior.Restrict);
		builder.HasOne<MessageMention>().WithMany().HasForeignKey((AgentReplyTask x) => new { x.TriggerMentionId, x.MeetingId })
			.HasPrincipalKey((MessageMention x) => new { x.ID, x.MeetingId })
			.OnDelete(DeleteBehavior.Restrict);
		builder.HasOne<MeetingParticipant>().WithMany().HasForeignKey((AgentReplyTask x) => new { x.SourceParticipantId, x.MeetingId })
			.HasPrincipalKey((MeetingParticipant x) => new { x.ID, x.MeetingId })
			.OnDelete(DeleteBehavior.Restrict);
		builder.HasOne<MeetingMessage>().WithMany().HasForeignKey((AgentReplyTask x) => new { x.ReplyMessageId, x.MeetingId })
			.HasPrincipalKey((MeetingMessage x) => new { x.ID, x.MeetingId })
			.OnDelete(DeleteBehavior.Restrict);
		builder.HasIndex((AgentReplyTask x) => new { x.MeetingId, x.AgentParticipantId, x.TriggerMessageId }).IsUnique();
		builder.HasIndex((AgentReplyTask x) => x.ReplyIdempotencyKey).IsUnique();
		builder.HasOne<MeetingMessage>().WithMany().HasForeignKey(x => new { x.ChainId, x.MeetingId })
			.HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Restrict);
		builder.HasOne<AgentReplyTask>().WithMany().HasForeignKey(x => new { x.ParentTaskId, x.MeetingId })
			.HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Restrict);
		builder.HasIndex(x => new { x.ReplyMessageId, x.MeetingId }).IsUnique().HasFilter("ReplyMessageId IS NOT NULL");
		builder.HasIndex((AgentReplyTask x) => new { x.MeetingId, x.AgentParticipantId, x.State, x.TriggerSequence, x.ID });
		builder.HasIndex((AgentReplyTask x) => new { x.MeetingId, x.AgentParticipantId, x.TriggerSequence });
		builder.HasIndex((AgentReplyTask x) => new { x.MeetingId, x.AgentParticipantId, x.TriggerSequence, x.ID })
			.HasFilter("State <> 'Replied' AND State <> 'Cancelled'");
	}
}
