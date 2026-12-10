using System.Text.Json;
using Meeting.Scene.Extension;
using Microsoft.Data.Sqlite;
using RoundTableMeeting.Scene.Sdk;

namespace Meeting.Scene.Tests;

public sealed class ReplyDeliveryTests
{
    [Fact]
    public void HandoffAndRepeatedReplyAcrossRestartPreserveSingleReply()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            Guid room = Guid.NewGuid(), generation = Guid.NewGuid(), human = Guid.NewGuid(), agent = Guid.NewGuid();
            var sender = new SceneContext(room, generation, human, new Dictionary<Guid, long> { [agent] = 1 }, true)
            {
                GetMembers = () => [new(human, "甲", SceneMemberType.Human), new(agent, "Native", SceneMemberType.Agent)]
            };
            var receiver = sender with { Actor = agent, IsCreator = false };
            using var scene = new MeetingScene();
            scene.Initialize(root.FullName);
            var send = JsonSerializer.SerializeToElement(new { content = "@native 请回复", submissionId = Guid.NewGuid() });
            scene.Invoke(sender, "send", send);
            scene.Invoke(sender, "send", send);
            var delivery = Assert.Single(scene.Pending());
            Assert.Equal(agent, delivery.Recipient);
            using var restarted = new MeetingScene();
            restarted.Initialize(root.FullName);
            Assert.Equal(delivery.Id, Assert.Single(restarted.Pending()).Id);
            restarted.Acknowledge(delivery.Id);
            Assert.Empty(restarted.Pending());
            var reply = JsonSerializer.SerializeToElement(new { taskId = delivery.Id, content = "收到" });
            Assert.Throws<ArgumentException>(() => restarted.Invoke(sender, "reply", reply));
            var first = JsonSerializer.SerializeToElement(restarted.Invoke(receiver, "reply", reply));
            var replay = JsonSerializer.SerializeToElement(scene.Invoke(receiver, "reply", reply));
            Assert.Equal(first.GetProperty("id").GetGuid(), replay.GetProperty("id").GetGuid());
            var web = restarted.PendingWebEvents();
            var tasks = web.Where(e => e.Name == SceneMemberTask.EventName).ToArray();
            Assert.Equal(2, tasks.Length);
            Assert.Equal(tasks[0].Payload.GetProperty("taskId").GetGuid(), tasks[1].Payload.GetProperty("taskId").GetGuid());
            Assert.False(tasks[0].Payload.GetProperty("completed").GetBoolean());
            Assert.True(tasks[1].Payload.GetProperty("completed").GetBoolean());
            web = web.Where(e => e.Name == "message.appended").ToArray();
            Assert.Equal(2, web.Count);
            Assert.Equal("收到", web[1].Payload.GetProperty("content").GetString());
            Assert.Equal(2, JsonSerializer.SerializeToElement(scene.Invoke(sender, "history", JsonSerializer.SerializeToElement(new {}))).GetProperty("items").GetArrayLength());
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
