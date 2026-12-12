using System.Text.Json;
using RoundTableMeeting.RoomChat.Extension;
using Microsoft.Data.Sqlite;
using RoundTableMeeting.Scene.Sdk;

namespace Meeting.Scene.Tests;

public sealed class RoomChatPolicyTests
{
    private sealed class Rule : ISceneChatSendRule, ISceneChatDeliveryRule
    {
        public bool AllowSend { get; set; }
        public Func<IReadOnlyList<ChatDeliveryTarget>> Targets { get; set; } = () => [];

        public void ValidateChatSend(SceneContext context, Guid? privateRecipient)
        {
            if (!AllowSend) throw new ArgumentException("场景已关闭发言。");
        }

        public IReadOnlyList<ChatDeliveryTarget> RouteChat(SceneContext context, ChatRoutingMessage message) => Targets();
    }

    [Fact]
    public void RetryingDeliveryPreservesPrivateAudienceAndDoesNotRepeatSubmission()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var author = Guid.NewGuid();
            var peer = Guid.NewGuid();
            var observer = Guid.NewGuid();
            var context = new SceneContext(Guid.NewGuid(), Guid.NewGuid(), author,
                () => new Dictionary<Guid, long> { [peer] = 1, [observer] = 1 }, true)
            {
                GetMembers = () => [new(author, "作者", SceneMemberType.Human),
                    new(peer, "收件人", SceneMemberType.Agent), new(observer, "旁观者", SceneMemberType.Agent)]
            };
            var input = JsonSerializer.SerializeToElement(new { recipient = peer, content = "私聊", submissionId = Guid.NewGuid() });
            var rule = new Rule();
            using var chat = new MeetingScene();
            chat.Initialize(root.FullName);
            object Send() => chat.Invoke(context, "send", input, rule, rule, "test");
            int CountMessages() => JsonSerializer.SerializeToElement(chat.Invoke(context, "history",
                JsonSerializer.SerializeToElement(new { }))).GetProperty("items").GetArrayLength();

            Assert.Throws<ArgumentException>(Send);
            Assert.Equal(0, CountMessages());
            Assert.Empty(chat.Pending());
            rule.AllowSend = true;
            Send();
            Send();
            Assert.Equal(1, CountMessages());

            var errors = new List<Exception>();
            rule.Targets = () => throw new InvalidOperationException("投递暂时失败");
            chat.RoutePending(_ => rule, errors.Add);
            Assert.Single(errors);
            Assert.Empty(chat.Pending());

            using var restarted = new MeetingScene();
            restarted.Initialize(root.FullName);
            rule.Targets = () => [new(observer, SceneDeliveryPurpose.Notification), new(peer, SceneDeliveryPurpose.Notification),
                new(peer, SceneDeliveryPurpose.Notification)];
            restarted.RoutePending(_ => rule, errors.Add);
            var delivery = Assert.Single(restarted.Pending());
            Assert.Equal(peer, delivery.Recipient);
            restarted.Acknowledge(delivery.Id);
            restarted.RoutePending(_ => rule, errors.Add);
            Assert.Empty(restarted.Pending());
            Assert.Single(errors);

            rule.Targets = () => [];
            chat.Invoke(context, "send", JsonSerializer.SerializeToElement(new {
                recipient = peer, content = "只存历史", submissionId = Guid.NewGuid() }), rule, rule, "test");
            chat.RoutePending(_ => rule, errors.Add);
            Assert.Empty(chat.Pending());
            Assert.Equal(2, CountMessages());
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
