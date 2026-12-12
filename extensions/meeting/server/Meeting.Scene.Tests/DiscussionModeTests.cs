using Meeting.Scene.Extension;
using System.Text.Json;
using RoundTableMeeting.RoomChat.Extension;
using Microsoft.Data.Sqlite;
using RoundTableMeeting.Scene.Sdk;

namespace Meeting.Scene.Tests;

public sealed class DiscussionModeTests
{
    [Fact]
    public void SwitchingModesPreservesTheOriginalTaskRules()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            Guid human = Guid.NewGuid(), agent = Guid.NewGuid();
            var owner = new SceneContext(Guid.NewGuid(), Guid.NewGuid(), human, () => new Dictionary<Guid,long> { [agent] = 1 }, true)
            {
                GetMembers = () => [new(human,"甲",SceneMemberType.Human),new(agent,"乙",SceneMemberType.Agent)]
            };
            var receiver = owner with {Actor = agent, IsCreator = false};
            using var scene = new MeetingScene();
            scene.Initialize(root.FullName);
            JsonElement Input(object value) => JsonSerializer.SerializeToElement(value);
            void SetMode(string mode) => scene.Invoke(owner,"setDiscussion",Input(new {mode}), null, new DefaultMeeting());
            void Send(string content)
            {
                var candidates = content.StartsWith("@乙") ? new[] {new {participantId=agent,startOffset=0,length=2}} : [];
                scene.Invoke(owner,"send",Input(new {content, candidates, submissionId = Guid.NewGuid()}), null, new DefaultMeeting(), "meeting");
                scene.RoutePending(_ => new DefaultMeeting(), error => throw error);
            }
            Assert.Throws<ArgumentException>(() => scene.Invoke(receiver,"setDiscussion",Input(new {mode="free"}), null, new DefaultMeeting()));
            Send("无点名");
            Assert.Empty(scene.Pending());
            SetMode("free");
            Send("大家可以接话");
            var optional = Assert.Single(scene.Pending());
            SetMode("directed");
            scene.Invoke(receiver,"skip",Input(new {taskId = optional.Id}));
            scene.Invoke(receiver,"skip",Input(new {taskId = optional.Id}));
            Assert.Throws<ArgumentException>(() => scene.Invoke(receiver,"reply",Input(new {taskId=optional.Id,content="迟到的回复"})));
            scene.Acknowledge(optional.Id);
            Send("@乙 请回复");
            var required = Assert.Single(scene.Pending());
            SetMode("free");
            Assert.Throws<ArgumentException>(() => scene.Invoke(receiver,"skip",Input(new {taskId=required.Id})));
            scene.Invoke(receiver,"reply",Input(new {taskId=required.Id,content="收到"}));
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
