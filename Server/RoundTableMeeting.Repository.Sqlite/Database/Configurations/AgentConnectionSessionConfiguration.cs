using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>配置 Agent 在会议中的连接会话 的 SQLite 表结构、字段和约束。</summary>
public sealed class AgentConnectionSessionConfiguration : IEntityTypeConfiguration<AgentConnectionSession>
{
	/// <inheritdoc/>
	public void Configure(EntityTypeBuilder<AgentConnectionSession> builder)
	{
		builder.ToTable("AgentConnectionSessions", delegate(TableBuilder<AgentConnectionSession> table)
		{
			table.HasCheckConstraint("CK_AgentConnectionSessions_State", "State IN ('Connected', 'Disconnected', 'Activating', 'Superseded')");
			table.HasCheckConstraint("CK_AgentConnectionSessions_CharacterLimit", "DeclaredContextCharacterLimit > 0");
			table.HasCheckConstraint("CK_AgentConnectionSessions_StateTimes", "(State IN ('Connected', 'Activating') AND DisconnectedAtUtc IS NULL) OR (State IN ('Disconnected', 'Superseded') AND DisconnectedAtUtc IS NOT NULL)");
		});
		builder.HasKey((AgentConnectionSession x) => x.ID);
		builder.HasAlternateKey((AgentConnectionSession x) => new { x.ID, x.MeetingId });
		builder.Property((AgentConnectionSession x) => x.Transport).HasMaxLength(64).IsRequired();
		builder.Property((AgentConnectionSession x) => x.State).HasConversion<string>().HasMaxLength(16)
			.IsRequired();
		builder.Property((AgentConnectionSession x) => x.McpTransportBinding).HasMaxLength(128).IsRequired();
		builder.Property((AgentConnectionSession x) => x.DeclaredContextCharacterLimit).IsRequired();
		builder.Property((AgentConnectionSession x) => x.ConnectedAtUtc).IsRequired();
		builder.Property((AgentConnectionSession x) => x.LastActivityAtUtc).IsRequired();
		builder.Property((AgentConnectionSession x) => x.CreatedAtUtc).IsRequired();
		builder.HasOne<Meeting>().WithMany().HasForeignKey((AgentConnectionSession x) => x.MeetingId)
			.OnDelete(DeleteBehavior.Restrict);
		builder.HasOne<MeetingParticipant>().WithMany().HasForeignKey((AgentConnectionSession x) => new { x.ParticipantId, x.MeetingId })
			.HasPrincipalKey((MeetingParticipant x) => new { x.ID, x.MeetingId })
			.OnDelete(DeleteBehavior.Restrict);
		builder.HasIndex((AgentConnectionSession x) => new { x.MeetingId, x.ParticipantId, x.State });
		builder.HasIndex((AgentConnectionSession x) => new { x.MeetingId, x.ParticipantId }).IsUnique().HasFilter("State IN ('Connected', 'Activating')");
		builder.HasIndex((AgentConnectionSession x) => x.McpTransportBinding).IsUnique();
	}
}
