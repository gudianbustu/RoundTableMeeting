using Meeting.Scene.Extension;
using System.Text.Json;
using RoundTableMeeting.RoomChat.Extension;
using Microsoft.Data.Sqlite;
using RoundTableMeeting.Scene.Sdk;

namespace Meeting.Scene.Tests;

public sealed class ReplyDeliveryTests
{
    [Fact]
    public void ReadingPublicMessagesCompletesOnlyOwnTasksThroughDisplayedMessage()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            Guid alice = Guid.NewGuid(), bob = Guid.NewGuid(), sender = Guid.NewGuid();
            var context = new SceneContext(Guid.NewGuid(), Guid.NewGuid(), sender, () => new Dictionary<Guid, long>(), false)
            {
                GetMembers = () => [new(alice, "Alice", SceneMemberType.Human), new(bob, "Bob", SceneMemberType.Human), new(sender, "发送者", SceneMemberType.Human)]
            };
            using var scene = new MeetingScene();
            scene.Initialize(root.FullName);
            Guid Send() => JsonSerializer.SerializeToElement(scene.Invoke(context, "send", JsonSerializer.SerializeToElement(
                new { content = "@Alice @Bob 请查收", candidates = new[]{new { participantId=alice,startOffset=0,length=6 },new {participantId=bob,startOffset=7,length=4}}, submissionId = Guid.NewGuid() }))).GetProperty("id").GetGuid();
            int Read(Guid actor, Guid messageId) => (int)scene.Invoke(context with { Actor = actor }, "markConversationRead",
                JsonSerializer.SerializeToElement(new { messageId }));
            var first = Send();
            var direct = JsonSerializer.SerializeToElement(scene.Invoke(context, "send", JsonSerializer.SerializeToElement(
                new { recipient = alice, content = "@Alice 私聊", candidates=new[]{new {participantId=alice,startOffset=0,length=6}}, submissionId = Guid.NewGuid() }))).GetProperty("id").GetGuid();
            var second = Send();
            Assert.Equal(1, Read(alice, first));
            Assert.Equal(0, Read(alice, first));
            Assert.Equal(1, Read(alice, second));
            Assert.Equal(2, Read(bob, second));
            Assert.Throws<ArgumentException>(() => Read(bob, direct));
            Assert.Equal(1, Read(alice, direct));
        }
        finally
        {
            using var pool = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = Path.Combine(root.FullName, "meeting.db"), ForeignKeys = true }.ToString());
            SqliteConnection.ClearPool(pool);
            root.Delete(true);
        }
    }

    [Fact]
    public void HandoffAndRepeatedReplyAcrossRestartPreserveSingleReply()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            Guid room = Guid.NewGuid(), generation = Guid.NewGuid(), human = Guid.NewGuid(), agent = Guid.NewGuid();
            var sender = new SceneContext(room, generation, human, () => new Dictionary<Guid, long> { [agent] = 1 }, true)
            {
                GetMembers = () => [new(human, "甲", SceneMemberType.Human), new(agent, "Native", SceneMemberType.Agent)]
            };
            var receiver = sender with { Actor = agent, IsCreator = false };
            using var scene = new MeetingScene();
            scene.Initialize(root.FullName);
            var send = JsonSerializer.SerializeToElement(new { content = "@Native 请回复", candidates = new[]{new {participantId=agent,startOffset=0,length=7}}, submissionId = Guid.NewGuid() });
            scene.Invoke(sender, "send", send, null, new DefaultMeeting());
            scene.Invoke(sender, "send", send, null, new DefaultMeeting());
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
