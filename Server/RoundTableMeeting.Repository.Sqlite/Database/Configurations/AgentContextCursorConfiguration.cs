using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

public sealed class AgentContextCursorConfiguration : IEntityTypeConfiguration<AgentContextCursor>
{
	public void Configure(EntityTypeBuilder<AgentContextCursor> builder)
	{
		builder.ToTable("AgentContextCursors", delegate(TableBuilder<AgentContextCursor> table)
		{
			table.HasCheckConstraint("CK_AgentContextCursors_Sequences", "DeliveredThroughSequence BETWEEN 0 AND 9007199254740991 AND AllocatedThroughSequence BETWEEN 0 AND 9007199254740991 AND DeliveredThroughSequence <= AllocatedThroughSequence");
		});
		builder.HasKey((AgentContextCursor x) => x.ID);
		builder.HasAlternateKey((AgentContextCursor x) => new { x.ID, x.MeetingId });
		builder.Property((AgentContextCursor x) => x.DeliveredThroughSequence).IsRequired();
		builder.Property((AgentContextCursor x) => x.AllocatedThroughSequence).IsRequired();
		builder.Property((AgentContextCursor x) => x.UpdatedAtUtc).IsRequired();
		builder.HasOne<Meeting>().WithMany().HasForeignKey((AgentContextCursor x) => x.MeetingId)
			.OnDelete(DeleteBehavior.Restrict);
		builder.HasOne<MeetingParticipant>().WithMany().HasForeignKey((AgentContextCursor x) => new { x.ParticipantId, x.MeetingId })
			.HasPrincipalKey((MeetingParticipant x) => new { x.ID, x.MeetingId })
			.OnDelete(DeleteBehavior.Restrict);
		builder.HasIndex((AgentContextCursor x) => new { x.MeetingId, x.ParticipantId }).IsUnique();
	}
}
