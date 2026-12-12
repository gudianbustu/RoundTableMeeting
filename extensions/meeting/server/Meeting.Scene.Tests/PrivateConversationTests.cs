using System.Text.Json;
using Meeting.Scene.Extension;
using RoundTableMeeting.RoomChat.Extension;
using Microsoft.Data.Sqlite;
using RoundTableMeeting.Scene.Sdk;

namespace Meeting.Scene.Tests;

public sealed class PrivateConversationTests
{
    [Fact]
    public void PrivateMessagesAndRepliesStayWithThePairEvenInFreeDiscussion()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            Guid human = Guid.NewGuid(), agent = Guid.NewGuid(), third = Guid.NewGuid();
            var alice = new SceneContext(Guid.NewGuid(), Guid.NewGuid(), human,
                () => new Dictionary<Guid,long> { [agent] = 1, [third] = 1 }, true)
            {
                GetMembers = () => [new(human,"甲",SceneMemberType.Human),new(agent,"乙",SceneMemberType.Agent),
                    new(third,"丙",SceneMemberType.Agent)]
            };
            using var scene = new MeetingScene();
            scene.Initialize(root.FullName);
            JsonElement Input(object value) => JsonSerializer.SerializeToElement(value);
            scene.Invoke(alice,"setDiscussion",Input(new {mode="free"}), null, new DefaultMeeting());
            var submission = Guid.NewGuid();
            var input = Input(new {submissionId=submission,content="@丙 私聊",recipient=agent});
            scene.Invoke(alice,"send",input);
            var task = Assert.Single(scene.Pending());
            Assert.Equal(agent,task.Recipient);
            Assert.Throws<ArgumentException>(() => scene.Invoke(alice,"send",Input(new {submissionId=submission,content="@丙 私聊"})));
            scene.Invoke(alice with { Actor=agent,IsCreator=false },"reply",Input(new {taskId=task.Id,content="私聊回复"}));
            var outsider = alice with {Actor=third,IsCreator=false};
            var history = Input(scene.Invoke(outsider,"history",Input(new {}))).GetProperty("items");
            Assert.Equal(1,history.GetArrayLength());
            var seen = Input(scene.Invoke(alice,"history",Input(new {}))).GetProperty("items");
            Assert.Equal(3,seen.GetArrayLength());
            Assert.Equal("private",seen[2].GetProperty("visibility").GetString());
            var privateEvents = scene.PendingWebEvents().Where(e => e.Name == "message.appended" && e.Recipients != null).ToArray();
            Assert.Equal(2,privateEvents.Length);
            Assert.All(privateEvents, e => Assert.True(e.Recipients!.ToHashSet().SetEquals([human,agent])));
            var next = Input(scene.Invoke(alice,"send",Input(new {submissionId=Guid.NewGuid(),content="公开"})));
            var publicHistory = Input(scene.Invoke(outsider,"history",Input(new {}))).GetProperty("items");
            Assert.Equal(2,publicHistory[1].GetProperty("sequence").GetInt32());
            Assert.Equal(next.GetProperty("id").GetGuid(),publicHistory[1].GetProperty("id").GetGuid());
        }
        finally
        {
            using var pool = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = Path.Combine(root.FullName,"meeting.db"), ForeignKeys = true }.ToString());
            SqliteConnection.ClearPool(pool);
            root.Delete(true);
        }
    }
}
