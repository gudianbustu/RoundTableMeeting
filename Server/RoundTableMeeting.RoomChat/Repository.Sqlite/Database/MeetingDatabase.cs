using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace RoundTableMeeting.RoomChat.Repository.Sqlite.Database;

public sealed class MeetingDatabase
{
    private readonly DbContextOptions<MeetingSceneDbContext> options;

    public MeetingDatabase(string extensionRoot)
    {
        var connection = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(Path.GetFullPath(extensionRoot), "meeting.db"),
            ForeignKeys = true
        };
        options = new DbContextOptionsBuilder<MeetingSceneDbContext>()
            .UseSqlite(connection.ToString()).Options;
    }

    public MeetingSceneDbContext Open() => new(options);

    public void Initialize()
    {
        using var db = Open();
        db.Database.Migrate();
    }
}

public sealed class MeetingDesignTimeFactory : IDesignTimeDbContextFactory<MeetingSceneDbContext>
{
    public MeetingSceneDbContext CreateDbContext(string[] args) =>
        new MeetingDatabase(Directory.GetCurrentDirectory()).Open();
}
