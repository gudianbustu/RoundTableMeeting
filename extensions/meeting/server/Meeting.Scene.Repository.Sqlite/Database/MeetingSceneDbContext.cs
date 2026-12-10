using Microsoft.EntityFrameworkCore;

namespace Meeting.Scene.Repository.Sqlite.Database;

public sealed class MeetingSceneDbContext(DbContextOptions<MeetingSceneDbContext> options) : DbContext(options)
{
    public DbSet<Meeting.Scene.Domain.Entities.MeetingMessage> MeetingMessages => Set<Meeting.Scene.Domain.Entities.MeetingMessage>();
    public DbSet<Meeting.Scene.Domain.Entities.MessageMention> MessageMentions => Set<Meeting.Scene.Domain.Entities.MessageMention>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(MeetingSceneDbContext).Assembly);
}
