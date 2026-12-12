using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RoundTableMeeting.RoomChat.Repository.Sqlite.Database;

// An immutable submission doubles as a retry receipt, change cursor and web outbox entry.
public sealed class MessageResponse
{
    public long Position { get; set; }
    public Guid ChangeId { get; set; } = Guid.NewGuid();
    public Guid Room { get; set; }
    public Guid Generation { get; set; }
    public Guid MessageId { get; set; }
    public Guid Actor { get; set; }
    public Guid OperationId { get; set; }
    public string BlockId { get; set; } = "";
    public string Value { get; set; } = "";
    public long Revision { get; set; }
    public bool Delivered { get; set; }
}

public sealed class MessageResponseConfiguration : IEntityTypeConfiguration<MessageResponse>
{
    public void Configure(EntityTypeBuilder<MessageResponse> builder)
    {
        builder.ToTable("MessageResponses");
        builder.HasKey(r => r.Position);
        builder.HasIndex(r => r.ChangeId).IsUnique();
        builder.HasIndex(r => new { r.Room, r.Actor, r.OperationId }).IsUnique();
        builder.HasIndex(r => new { r.MessageId, r.BlockId, r.Actor, r.Revision }).IsUnique();
        builder.HasIndex(r => new { r.Room, r.Position });
        builder.HasIndex(r => r.Delivered);
    }
}
