using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>一个账号的每个网页独立建立订阅。</summary>
public sealed class AccountPageSubscriptionConfiguration : IEntityTypeConfiguration<AccountPageSubscription>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<AccountPageSubscription> b)
    {
        b.ToTable("AccountPageSubscriptions");
        b.HasKey(x => new { x.UserId, x.SubscriptionId });
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
