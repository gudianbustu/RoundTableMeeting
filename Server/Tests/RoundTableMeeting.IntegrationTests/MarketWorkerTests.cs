using System.Text.Json;
using RoundTableMeeting.Market.Worker;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.IntegrationTests;

public sealed class MarketWorkerTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("roundtable-worker-");
    private readonly Guid actor = Guid.NewGuid();
    private readonly Guid message = Guid.NewGuid();
    private readonly Guid agent = Guid.NewGuid();
    private int callbacks;

    private ISceneExtension Launch(string version = "1.0.0", Type? implementation = null)
    {
        var server = root.CreateSubdirectory("server");
        var dll = Path.Combine(server.FullName, "lab.dll");
        File.Copy((implementation ?? typeof(MarketTestExtension)).Assembly.Location, dll);
        File.WriteAllText(Path.Combine(root.FullName, "extension.json"),
            JsonSerializer.Serialize(new { id = "lab", version, server = new { entry = "server/lab.dll" } }));
        return SceneWorker.Launch(root.FullName, dll);
    }

    private SceneContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), actor,
        () => { callbacks++; return new Dictionary<Guid, long> { [agent] = 7 }; }, true)
    {
        GetMembers = () => { callbacks++; return [new(actor, "小明", SceneMemberType.Human)]; },
        ReadPublicMessage = id => { callbacks++; return id == message ? new("小明", "公屏消息") : null; }
    };

    private static T Capability<T>(ISceneExtension scene) =>
        Assert.IsAssignableFrom<T>(((IServiceProvider)scene).GetService(typeof(T)));

    private static JsonElement Ping(ISceneExtension scene, SceneContext context) =>
        Assert.IsType<JsonElement>(scene.Invoke(context, "lab_ping", JsonSerializer.SerializeToElement(new { number = 42 })));

    public void Dispose() => root.Delete(true);

    [Fact]
    public void LaunchUsesDedicatedProcessAndResolvesOnlyRequestedData()
    {
        using var scene = Launch();
        Assert.True(((IWorkerStatus)scene).IsAlive);
        Assert.Equal("lab_ping", Assert.Single(scene.Tools).Name);
        var context = Context();
        var result = Ping(scene, context);
        Assert.NotEqual(Environment.ProcessId, result.GetProperty("pid").GetInt32());
        Assert.Equal(actor, result.GetProperty("actor").GetGuid());
        Assert.True(result.GetProperty("isCreator").GetBoolean());
        Assert.Equal(42, result.GetProperty("input").GetProperty("number").GetInt32());
        Assert.Equal(0, callbacks);
        var values = Assert.IsType<JsonElement>(scene.Invoke(context, "context", JsonSerializer.SerializeToElement(message)));
        Assert.Equal(3, callbacks);
        Assert.Equal(agent, values.GetProperty("agent").GetGuid());
        Assert.Equal("小明", values.GetProperty("member").GetString());
        Assert.Equal("公屏消息", values.GetProperty("message").GetString());
        Assert.True(context.StateChanged);
        var intent = Assert.IsType<SceneTransferIntent>(scene.Invoke(context, "intent", JsonSerializer.SerializeToElement(new { })));
        Assert.Equal("demo", intent.Parameters["key"]);
    }

    [Fact]
    public async Task ChatRulesAndOutboxNotificationsRemainReentrantAndAcknowledgeBothKinds()
    {
        using var scene = Launch();
        var context = Context();
        var send = Capability<ISceneChatSendRule>(scene);
        send.ValidateChatSend(context, null);
        Assert.Equal("仅限公屏", Assert.Throws<ArgumentException>(() => send.ValidateChatSend(context, actor)).Message);
        var discussion = Capability<ISceneMeetingDiscussion>(scene);
        Assert.Same(discussion, Capability<ISceneChatDeliveryRule>(scene));
        Assert.Equal((true, "已切换"), discussion.ChangeMode(context, "free"));
        Assert.Equal(message.ToString("N"), discussion.ReplyGuide(message, false));
        Assert.Equal("对局", Assert.Single(discussion.RouteChat(context, new(null, [], false, false) { Content = "对局" })).Guide);
        var web = Capability<ISceneWebEventSource>(scene);
        Assert.Same(web, Capability<ISceneOutbox>(scene));
        var pending = new TaskCompletionSource<IReadOnlyList<SceneDelivery>>(TaskCreationOptions.RunContinuationsAsynchronously);
        web.OutboxChanged += () => pending.TrySetResult(web.Pending());
        scene.Notify(new("probe", context.Room, context.Generation, actor));
        var delivery = Assert.Single(await pending.Task.WaitAsync(TestContext.Current.CancellationToken));
        var browser = Assert.Single(web.PendingWebEvents());
        Assert.Equal(actor, delivery.Recipient);
        Assert.Equal("ready", browser.Name);
        web.Acknowledge(delivery.Id);
        web.Acknowledge(browser.Id);
        Assert.Empty(web.Pending());
        Assert.Empty(web.PendingWebEvents());
    }

    [Fact]
    public void UnsupportedCapabilitiesStayAbsent()
    {
        using var scene = Launch(implementation: typeof(RoomChat.Extension.MeetingScene));
        var provider = Assert.IsAssignableFrom<IServiceProvider>(scene);
        Assert.Null(provider.GetService(typeof(ISceneChatSendRule)));
        Assert.Null(provider.GetService(typeof(ISceneMeetingDiscussion)));
        Assert.Null(provider.GetService(typeof(ISceneChatDeliveryRule)));
        Assert.NotNull(provider.GetService(typeof(ISceneBinaryExtension)));
    }

    [Fact]
    public async Task BinaryChannelStreamsMultipleChunksAndWritesOnlyInsideAuthorizedCommit()
    {
        using var scene = Launch();
        var context = Context();
        var transfer = Capability<ISceneBinaryExtension>(scene);
        var token = TestContext.Current.CancellationToken;
        var written = Path.Combine(root.FullName, "written");
        var bytes = new byte[230000];
        Random.Shared.NextBytes(bytes);
        using var upload = new MemoryStream(bytes);
        var request = new SceneBinaryRequest("POST", new Dictionary<string, string>(), "application/x-lab", upload);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => transfer.TransferAsync(context, "echo", request,
            _ => throw new UnauthorizedAccessException(), token));
        Assert.False(File.Exists(written));
        await Assert.ThrowsAsync<ArgumentException>(() => transfer.TransferAsync(context, "fail", request,
            write => { write(); return Task.CompletedTask; }, token));
        upload.Position = 0;
        var result = await transfer.TransferAsync(context, "echo", request, write =>
        {
            Assert.False(File.Exists(written));
            write();
            Assert.Equal("小明", File.ReadAllText(written));
            return Task.CompletedTask;
        }, token);
        await using var body = result.Body!;
        Assert.True(body.CanSeek);
        Assert.Equal("echo.bin", result.DownloadName);
        Assert.Equal(request.ContentType, result.ContentType);
        using var response = new MemoryStream();
        await body.CopyToAsync(response, token);
        Assert.Equal(bytes, response.ToArray());
    }

    [Fact]
    public async Task SimultaneousCallsNeverExchangeRoomIdentitiesOrResponses()
    {
        using var scene = Launch();
        var tasks = Enumerable.Range(0, 8).Select(i => Task.Run(() =>
        {
            var context = Context() with { Actor = Guid.NewGuid(), Room = Guid.NewGuid() };
            var reply = scene.Invoke(context, "lab_ping", JsonSerializer.SerializeToElement(i));
            var result = Assert.IsType<JsonElement>(reply);
            Assert.Equal(context.Actor, result.GetProperty("actor").GetGuid());
            Assert.Equal(i, result.GetProperty("input").GetInt32());
        }, TestContext.Current.CancellationToken));
        await Task.WhenAll(tasks);
    }

    [Fact]
    public async Task CancellingAStartedTransferDoesNotConsumeTheNextCall()
    {
        using var scene = Launch();
        var context = Context();
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var outbox = Capability<ISceneOutbox>(scene);
        outbox.OutboxChanged += cancelled.Cancel;
        var request = new SceneBinaryRequest("POST", new Dictionary<string, string>(), null, Stream.Null);
        var transfer = Capability<ISceneBinaryExtension>(scene);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transfer.TransferAsync(context, "await-cancellation",
            request, _ => throw new InvalidOperationException("取消后不能提交"), cancelled.Token));
        Assert.Equal(actor, Ping(scene, context).GetProperty("actor").GetGuid());
    }

    [Fact]
    public async Task UnexpectedExitFailsThePendingCallAndRaisesStatusNotification()
    {
        using var scene = Launch();
        var status = (IWorkerStatus)scene;
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        status.Exited += () => exited.TrySetResult();
        var context = Context();
        Assert.NotEqual(Environment.ProcessId, Ping(scene, context).GetProperty("pid").GetInt32());
        Assert.Throws<IOException>(() => scene.Invoke(context, "exit", JsonSerializer.SerializeToElement(new { })));
        await exited.Task.WaitAsync(TestContext.Current.CancellationToken);
        Assert.False(status.IsAlive);
        Assert.Throws<InvalidOperationException>(() => Ping(scene, context));
    }

    [Fact]
    public void FailedInitializationReleasesFilesAndRejectsInvalidWorkerArguments()
    {
        Assert.NotEqual(0, SceneWorker.Run(["--scene-worker", "0", "1", "2"]));
        Assert.Throws<IOException>(() => Launch("3.0.0"));
        Assert.Equal("unfinished migration", File.ReadAllText(Path.Combine(root.FullName, "session.db")));
        root.Delete(true);
        root.Create();
    }
}
