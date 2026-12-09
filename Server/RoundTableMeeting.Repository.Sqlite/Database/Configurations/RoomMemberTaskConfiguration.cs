using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>成员待办约束。</summary>
public sealed class RoomMemberTaskConfiguration : IEntityTypeConfiguration<RoomMemberTask>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<RoomMemberTask> builder)
    {
        builder.ToTable("RoomMemberTasks");
        builder.HasKey(x => new { x.MeetingId, x.ExtensionId, x.ParticipantId, x.TaskId });
        builder.HasOne<MeetingParticipant>().WithMany().HasForeignKey(x => new { x.ParticipantId, x.MeetingId })
            .HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Cascade);
    }
}
