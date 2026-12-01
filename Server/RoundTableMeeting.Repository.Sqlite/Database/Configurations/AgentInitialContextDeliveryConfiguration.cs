using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 Agent初始上下文投递 的 SQLite 表结构、字段和约束。</summary>
public sealed class AgentInitialContextDeliveryConfiguration : IEntityTypeConfiguration<AgentInitialContextDelivery>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<AgentInitialContextDelivery> builder)
    {
        builder.ToTable("AgentInitialContextDeliveries", table =>
        {
            table.HasCheckConstraint("CK_AgentInitial_Context", "SnapshotSequence BETWEEN 0 AND 9007199254740991 AND DeclaredCharacterLimit > 0 AND DeliveredCharacterCount >= 0 AND TruncatedMessageCount >= 0 AND ((Truncated = 0 AND TruncatedMessageCount = 0) OR (Truncated = 1 AND TruncatedMessageCount > 0)) AND ((OverLimit = 0 AND DeliveredCharacterCount <= DeclaredCharacterLimit) OR (OverLimit = 1 AND DeliveredCharacterCount > DeclaredCharacterLimit))");
            table.HasCheckConstraint("CK_AgentInitial_Range", "(SnapshotSequence = 0 AND CandidateFirstSequence IS NULL AND CandidateLastSequence IS NULL AND DeliveredFirstSequence IS NULL AND DeliveredLastSequence IS NULL AND DeliveredCharacterCount = 0 AND TruncatedMessageCount = 0 AND Truncated = 0 AND OverLimit = 0) OR (SnapshotSequence > 0 AND CandidateFirstSequence IS NOT NULL AND CandidateLastSequence IS NOT NULL AND DeliveredFirstSequence IS NOT NULL AND DeliveredLastSequence IS NOT NULL AND DeliveredCharacterCount > 0 AND CandidateFirstSequence = 1 AND CandidateLastSequence = SnapshotSequence AND DeliveredFirstSequence BETWEEN 1 AND SnapshotSequence AND DeliveredLastSequence = SnapshotSequence AND TruncatedMessageCount = DeliveredFirstSequence - 1)");
            table.HasCheckConstraint("CK_AgentInitial_Confirmation", "(State = 'Prepared' AND ConfirmedAtUtc IS NULL) OR (State = 'Confirmed' AND ConfirmedAtUtc IS NOT NULL AND ConfirmedAtUtc >= CreatedAtUtc)");
        });
        builder.HasKey(x => x.ID);
        builder.Property(x => x.ContextFormatVersion).HasMaxLength(64).IsRequired();
        builder.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
        builder.HasOne<AgentConnectionSession>().WithMany().HasForeignKey(x => new { x.ConnectionSessionId, x.MeetingId, x.ParticipantId })
            .HasPrincipalKey(x => new { x.ID, x.MeetingId, x.ParticipantId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.ConnectionSessionId).IsUnique();
    }
}
