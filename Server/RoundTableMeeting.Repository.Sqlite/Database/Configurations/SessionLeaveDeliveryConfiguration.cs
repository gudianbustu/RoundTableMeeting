using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>为目标成员代次的同一请求保存一份指引。</summary>
public sealed class SessionLeaveDeliveryConfiguration : IEntityTypeConfiguration<SessionLeaveDelivery>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<SessionLeaveDelivery> builder)
    {
        builder.ToTable("SessionLeaveDeliveries");
        builder.HasKey(x => x.ID);
        builder.HasIndex(x => new { x.MeetingId, x.ParticipantId, x.RemovalEpoch, x.RequestId }).IsUnique();
        builder.HasOne<MeetingParticipant>().WithMany().HasForeignKey(x => new { x.ParticipantId, x.MeetingId })
            .HasPrincipalKey(x => new { x.ID, x.MeetingId }).OnDelete(DeleteBehavior.Cascade);
    }
}
