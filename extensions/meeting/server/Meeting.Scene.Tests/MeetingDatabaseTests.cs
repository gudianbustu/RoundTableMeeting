using RoundTableMeeting.RoomChat.Domain.Entities;
using RoundTableMeeting.RoomChat.Repository.Sqlite.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Meeting.Scene.Tests;

public sealed class MeetingDatabaseTests
{
    [Fact]
    public void InitializesInExtensionRootAndPreservesMessagesOnRestart()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var database = new MeetingDatabase(root.FullName);
            database.Initialize();
            var room = Guid.NewGuid();
            using (var db = database.Open())
            {
                db.MeetingMessages.Add(MeetingMessage.CreateSystem(room, 1, "会议", "讨论开始", Guid.NewGuid(), DateTimeOffset.UtcNow));
                db.SaveChanges();
            }

            var restarted = new MeetingDatabase(root.FullName);
            restarted.Initialize();
            using var reopened = restarted.Open();
            Assert.True(File.Exists(Path.Combine(root.FullName, "meeting.db")));
            Assert.NotEmpty(reopened.Database.GetAppliedMigrations());
            Assert.Empty(reopened.Database.GetPendingMigrations());
            Assert.Equal("讨论开始", reopened.MeetingMessages.Single(m => m.MeetingId == room).Content);
        }
        finally
        {
            using var pool = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(root.FullName, "meeting.db"),
                ForeignKeys = true
            }.ToString());
            SqliteConnection.ClearPool(pool);
            root.Delete(true);
        }
    }
}
