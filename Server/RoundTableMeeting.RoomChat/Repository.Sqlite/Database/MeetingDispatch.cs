using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RoundTableMeeting.RoomChat.Repository.Sqlite.Database;

public sealed class MeetingDispatch
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid Room { get; set; }
    public Guid Generation { get; set; }
    public Guid MessageId { get; set; }
    public Guid? Recipient { get; set; }
    public long Epoch { get; set; }
    public string Guide { get; set; } = "";
    public Guid? MemberTaskId { get; set; }
    public bool TaskCompleted { get; set; }
    public bool DesktopNotification { get; set; }
    public string? RoutingJson { get; set; }
    public bool NotificationOnly { get; set; }
    public bool Optional { get; set; }
    public bool Skipped { get; set; }
    public string? DiscussionMode { get; set; }
    public bool HandedOff { get; set; }
    public Guid? ReplyId { get; set; }
}

public sealed class MeetingDispatchConfiguration : IEntityTypeConfiguration<MeetingDispatch>
{
    public void Configure(EntityTypeBuilder<MeetingDispatch> builder)
    {
        builder.ToTable("MeetingDispatches");
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.HandedOff, x.Recipient });
        builder.HasIndex(x => x.ReplyId).IsUnique();
    }
}
