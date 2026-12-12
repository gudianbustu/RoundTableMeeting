using System.Text.Json;
using RoundTableMeeting.RoomChat.Extension;
using Microsoft.Data.Sqlite;
using RoundTableMeeting.Scene.Sdk;

namespace Meeting.Scene.Tests;

public sealed class TextDraftTests
{
    [Fact]
    public void UnpublishedPartsSurviveRestartAndStayPrivateToTheAuthor()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var agent = Guid.NewGuid();
            var other = Guid.NewGuid();
            var context = new SceneContext(Guid.NewGuid(), Guid.NewGuid(), agent,
                () => new Dictionary<Guid, long> { [agent] = 1, [other] = 1 }, false)
            {
                GetMembers = () => [new(agent, "甲", SceneMemberType.Agent), new(other, "乙", SceneMemberType.Agent)]
            };
            var draftId = Guid.NewGuid();
            JsonElement Part(int index, string content) => JsonSerializer.SerializeToElement(new { draftId, index, partCount = 2, totalBytes = 6, content });
            using (var first = new MeetingScene())
            {
                first.Initialize(root.FullName);
                first.Invoke(context, "stage_text_part", Part(1, "乙"));
            }
            using var scene = new MeetingScene();
            scene.Initialize(root.FullName);
            var input = JsonSerializer.SerializeToElement(new { draftId, destination = "private", recipient = other });
            Assert.Throws<ArgumentException>(() => scene.Invoke(context, "submit_staged_text", input));
            scene.Invoke(context, "stage_text_part", Part(0, "甲"));
            Assert.Throws<ArgumentException>(() => scene.Invoke(context with { Actor = other }, "submit_staged_text",
                JsonSerializer.SerializeToElement(new { draftId, destination = "public" })));
            var published = JsonSerializer.SerializeToElement(scene.Invoke(context, "submit_staged_text", input));
            Assert.Equal("甲乙", published.GetProperty("content").GetString());
            Assert.Equal(other, published.GetProperty("recipient").GetGuid());
            using var restarted = new MeetingScene();
            restarted.Initialize(root.FullName);
            var replay = JsonSerializer.SerializeToElement(restarted.Invoke(context, "submit_staged_text", input));
            Assert.Equal(published.GetProperty("id").GetGuid(), replay.GetProperty("id").GetGuid());
            Assert.Throws<ArgumentException>(() => restarted.Invoke(context, "submit_staged_text",
                JsonSerializer.SerializeToElement(new { draftId, destination = "public" })));
        }
        finally
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = Path.Combine(root.FullName, "meeting.db"), ForeignKeys = true }.ToString());
            SqliteConnection.ClearPool(connection);
            root.Delete(true);
        }
    }
}
