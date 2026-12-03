using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>隔离同一身份的各个网页订阅和确认位置。</summary>
public sealed class WebEventSubscriptionConfiguration : IEntityTypeConfiguration<WebEventSubscription>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<WebEventSubscription> builder)
    {
        builder.ToTable("WebEventSubscriptions");
        builder.HasKey(x => new { x.MeetingId, x.ReceiverId, x.SubscriptionId });
        builder.HasOne<MeetingParticipant>().WithMany().HasForeignKey(x => x.ReceiverId).OnDelete(DeleteBehavior.Cascade);
    }
}
