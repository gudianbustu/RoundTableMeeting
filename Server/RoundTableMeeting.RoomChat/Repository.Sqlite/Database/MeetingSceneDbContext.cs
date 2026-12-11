using Microsoft.EntityFrameworkCore;

namespace RoundTableMeeting.RoomChat.Repository.Sqlite.Database;

public sealed class MeetingSceneDbContext(DbContextOptions<MeetingSceneDbContext> options) : DbContext(options)
{
    public DbSet<RoundTableMeeting.RoomChat.Domain.Entities.MeetingMessage> MeetingMessages => Set<RoundTableMeeting.RoomChat.Domain.Entities.MeetingMessage>();
    public DbSet<RoundTableMeeting.RoomChat.Domain.Entities.MessageMention> MessageMentions => Set<RoundTableMeeting.RoomChat.Domain.Entities.MessageMention>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(MeetingSceneDbContext).Assembly);
}
