using System.Text.Json;
using RoundTableMeeting.Scene.Sdk;
using RoundTableMeeting.Scenes;
using static RoundTableMeeting.Market.Worker.WorkerPipe;

namespace RoundTableMeeting.Market.Worker;

/// <summary>在工作进程内加载一个插件，将授权上下文中的委托还原为本次调用专属的回调。</summary>
internal sealed class SceneWorkerSession
{
    private readonly Lock cancellationGate = new();
    private readonly Lock callbacks = new();
    private CancellationTokenSource? active;
    private Guid current, cancelled;
    private WorkerPipe pipe = null!;
    private ISceneExtension extension = null!;

    internal int Run(Stream input, Stream output, Guid token)
    {
        using var connection = new WorkerPipe(input, output, Signal);
        pipe = connection;
        var start = pipe.Receive();
        if (start.Kind != "start" || start.Id != token) return 2;
        var startup = start.Read<Startup>();
        var serverRoot = Path.GetFullPath(Path.Combine(startup.Directory, "server")) + Path.DirectorySeparatorChar;
        if (!Path.IsPathFullyQualified(startup.Directory) ||
            !Path.GetFullPath(startup.Server).StartsWith(serverRoot, StringComparison.Ordinal) ||
            !startup.Server.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return 2;
        extension = SceneCatalog.CreateLocal(startup.Server);
        using (extension) Serve(token, startup.Directory);
        pipe.Send(Guid.Empty, "stopped");
        return 0;
    }

    private void Serve(Guid token, string directory)
    {
        extension.Initialize(directory);
        var outbox = extension as ISceneOutbox;
        if (outbox != null) outbox.OutboxChanged += Changed;
        try
        {
            pipe.Send(token, "ready", new Features([.. extension.Tools], extension is ISceneChatSendRule,
                extension is ISceneChatDeliveryRule, extension is ISceneMeetingDiscussion,
                outbox != null, extension is ISceneWebEventSource, extension is ISceneBinaryExtension));
            while (true)
            {
                var frame = pipe.Receive();
                if (frame.Kind == "stop") break;
                if (frame.Kind != "call" || frame.Id == Guid.Empty) throw new InvalidDataException("无效的插件调用。");
                Execute(frame.Id, frame.Read<Request>());
            }
        }
        finally { if (outbox != null) outbox.OutboxChanged -= Changed; }
    }

    private void Changed() => pipe.Send(Guid.Empty, "changed");

    private void Signal(Frame frame)
    {
        if (frame.Kind != "cancel") return;
        lock (cancellationGate)
        {
            if (current == frame.Id && active != null) _ = active.CancelAsync();
            else cancelled = frame.Id;
        }
    }

    private void Execute(Guid id, Request request)
    {
        using var source = new CancellationTokenSource();
        lock (cancellationGate)
        {
            active = source;
            current = id;
            if (cancelled == id) source.Cancel();
        }
        var context = request.Actor is { } actor ? Context(id, actor) : null;
        string kind;
        object? value = null;
        try
        {
            var result = Dispatch(id, request, context!, source.Token);
            kind = result is SceneTransferIntent ? "intent" : "result";
            value = JsonSerializer.SerializeToElement(result, Json);
        }
        catch (ArgumentException error) { kind = "argument"; value = error.Message; }
        catch (OperationCanceledException) { kind = "cancelled"; }
        catch (Exception) { kind = "failed"; }
        finally
        {
            // 等待已发起的回调返回，且不允许插件在调用结束后继续访问宿主上下文。
            lock (callbacks)
            lock (cancellationGate) { current = Guid.Empty; active = null; }
        }
        pipe.Send(id, kind, value, context?.StateChanged == true);
    }

    private SceneContext Context(Guid id, Actor actor) =>
        new(actor.Room, actor.Generation, actor.Member,
            () => Callback(id, "agents").Read<Dictionary<Guid, long>>(), actor.Creator)
        {
            GetMembers = () => Callback(id, "members").Read<SceneMember[]>(),
            ReadPublicMessage = key => Callback(id, "message", key).Read<ScenePublicMessage?>()
        };

    private object? Dispatch(Guid id, Request request, SceneContext context, CancellationToken ct)
    {
        T Read<T>() => request.Input.Deserialize<T>(Json)!;
        switch (request.Operation)
        {
            case "invoke":
                var action = Read<ActionInput>();
                return extension.Invoke(context, action.Action, action.Input);
            case "notify":
                extension.Notify(Read<SceneNotice>());
                return null;
            case "validate":
                ((ISceneChatSendRule)extension).ValidateChatSend(context, Read<Guid?>());
                return null;
            case "route": return ((ISceneChatDeliveryRule)extension).RouteChat(context, Read<ChatRoutingMessage>());
            case "mode":
                var (free, notice) = ((ISceneMeetingDiscussion)extension).ChangeMode(context, Read<string?>());
                return new Mode(free, notice);
            case "guide":
                var guide = Read<Guide>();
                return ((ISceneMeetingDiscussion)extension).ReplyGuide(guide.Task, guide.Optional);
            case "pending": return ((ISceneOutbox)extension).Pending();
            case "web": return ((ISceneWebEventSource)extension).PendingWebEvents();
            case "ack":
                ((ISceneOutbox)extension).Acknowledge(Read<Guid>());
                return null;
            case "transfer": return TransferAsync(id, context, Read<Upload>(), ct).GetAwaiter().GetResult();
            default: throw new InvalidDataException("未知插件操作。");
        }
    }

    private Frame Callback(Guid id, string name, object? value = null, Action? write = null)
    {
        lock (callbacks)
        {
            lock (cancellationGate)
                if (id != current) throw new InvalidOperationException("本次插件调用已经结束。");
            pipe.Send(id, name, value);
            var response = pipe.Receive();
            if (write != null && response.Id == id && response.Kind == "write")
            {
                try { write(); pipe.Send(id, "written"); }
                catch (ArgumentException error) { pipe.Send(id, "argument", error.Message); }
                catch (Exception) { pipe.Send(id, "failed"); }
                response = pipe.Receive();
            }
            if (response.Id != id || response.Kind != "answer")
                throw new InvalidOperationException("宿主未授权本次插件回调。");
            return response;
        }
    }

    private async Task<Download> TransferAsync(Guid id, SceneContext context, Upload upload, CancellationToken ct)
    {
        using var body = new RequestBody(size => Callback(id, "read", size).Read<byte[]>());
        var request = new SceneBinaryRequest(upload.Method, upload.Parameters, upload.ContentType, body);
        var result = await ((ISceneBinaryExtension)extension).TransferAsync(context, upload.Operation, request, write =>
        {
            Callback(id, "commit", write: write);
            return Task.CompletedTask;
        }, ct);
        if (result.Body != null)
        {
            await using var stream = result.Body;
            var buffer = new byte[81920];
            int count;
            while ((count = await stream.ReadAsync(buffer, ct)) != 0)
                Callback(id, "append", buffer.AsMemory(0, count));
        }
        return new(result.Status, result.Body != null, result.ContentType, result.DownloadName);
    }

    private sealed class RequestBody(Func<int, byte[]> read) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count == 0) return 0;
            var chunk = read(count);
            chunk.CopyTo(buffer, offset);
            return chunk.Length;
        }
    }
}
