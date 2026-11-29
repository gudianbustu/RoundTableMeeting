using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

public sealed class AgentConnectionRecoveryConfiguration : IEntityTypeConfiguration<AgentConnectionSession>
{
    public void Configure(EntityTypeBuilder<AgentConnectionSession> builder)
    {
        builder.Property(x => x.ConnectionGeneration).HasDefaultValue(1L);
        builder.Property(x => x.BindingVersion).HasDefaultValue(1L);
        builder.Property(x => x.ReliabilityMode).HasMaxLength(32).HasDefaultValue("legacy_v1");
        builder.Property(x => x.RecoveryKeyHash).HasMaxLength(64);
        builder.Property(x => x.DisconnectReason).HasMaxLength(64);
        builder.HasAlternateKey(x => new { x.ID, x.MeetingId, x.ParticipantId });
        builder.HasAlternateKey(x => new { x.ID, x.MeetingId, x.ParticipantId, x.ConnectionGeneration });
        builder.HasOne<AgentConnectionSession>().WithMany().HasForeignKey(x => new { x.SupersededByConnectionId, x.MeetingId, x.ParticipantId })
            .HasPrincipalKey(x => new { x.ID, x.MeetingId, x.ParticipantId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.State, x.LeaseExpiresAtUtc });
        builder.ToTable("AgentConnectionSessions", table =>
        {
            table.HasCheckConstraint("CK_AgentConnections_Versions", "ConnectionGeneration BETWEEN 1 AND 9007199254740991 AND BindingVersion BETWEEN 1 AND 9007199254740991");
            table.HasCheckConstraint("CK_AgentConnections_Mode", "(ReliabilityMode = 'legacy_v1' AND RecoveryKeyHash IS NULL AND LeaseExpiresAtUtc IS NULL) OR (ReliabilityMode = 'explicit_ack_v1' AND RecoveryKeyHash IS NOT NULL AND length(RecoveryKeyHash) = 64 AND RecoveryKeyHash NOT GLOB '*[^0-9A-Fa-f]*' AND (State != 'Connected' OR LeaseExpiresAtUtc IS NOT NULL))");
            table.HasCheckConstraint("CK_AgentConnections_Replacement", "SupersededByConnectionId IS NULL OR (State = 'Superseded' AND SupersededByConnectionId != ID)");
        });
    }
}
