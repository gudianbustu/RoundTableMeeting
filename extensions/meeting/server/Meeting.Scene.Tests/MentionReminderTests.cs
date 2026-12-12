using System.Text.Json;
using RoundTableMeeting.RoomChat.Extension;
using Microsoft.Data.Sqlite;
using RoundTableMeeting.Scene.Sdk;

namespace Meeting.Scene.Tests;

public sealed class MentionReminderTests
{
    [Fact]
    public void OnlyMentionedHumanReceivesRuleEvent()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            Guid sender = Guid.NewGuid(), recipient = Guid.NewGuid(), other = Guid.NewGuid();
            var context = new SceneContext(Guid.NewGuid(), Guid.NewGuid(), sender, () => new Dictionary<Guid, long>(), true)
            {
                GetMembers = () => [new(sender, "Alice", SceneMemberType.Human), new(recipient, "Bob", SceneMemberType.Human),
                    new(other, "Charlie", SceneMemberType.Human)]
            };
            using var scene = new MeetingScene();
            scene.Initialize(root.FullName);
            scene.Invoke(context, "send", JsonSerializer.SerializeToElement(new { content = "@Bob 请查看", candidates = new[] { new {participantId=recipient,startOffset=0,length=4} }, submissionId = Guid.NewGuid() }));
            var reminder = Assert.Single(scene.PendingWebEvents(), e => e.Name == SceneReminder.EventName);
            Assert.Equal(recipient, Assert.Single(reminder.Recipients!));
            Assert.Equal("room.chat.mentioned", reminder.Payload.GetProperty("type").GetString());
            Assert.Empty(reminder.Payload.GetProperty("data").EnumerateObject());
        }
        finally
        {
            using var pool = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = Path.Combine(root.FullName, "meeting.db"), ForeignKeys = true }.ToString());
            SqliteConnection.ClearPool(pool);
            root.Delete(true);
        }
    }
}
