using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>约束每个成员代次只登记一次入会事实并随所属会议清理。</summary>
public sealed class MeetingJoinFactConfiguration : IEntityTypeConfiguration<MeetingJoinFact>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<MeetingJoinFact> builder)
    {
        builder.ToTable("MeetingJoinFacts");
        builder.HasKey(fact => fact.ID);
        builder.HasIndex(fact => new { fact.MeetingId, fact.ParticipantId, fact.MembershipRevision }).IsUnique();
        builder.HasOne<Meeting>().WithMany().HasForeignKey(fact => fact.MeetingId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<MeetingParticipant>().WithMany().HasForeignKey(fact => fact.ParticipantId).OnDelete(DeleteBehavior.Cascade);
    }
}
