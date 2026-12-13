using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using RoundTableMeeting.Scene.Sdk;
using static RoundTableMeeting.Market.Worker.WorkerPipe;

namespace RoundTableMeeting.Market.Worker;

/// <summary>宿主只公开工作进程确认支持的场景能力，单次调用结束后释放回调上下文。</summary>
internal sealed class SceneWorkerProxy : ISceneExtension, IServiceProvider, IWorkerStatus
{
    private readonly Process process;
    private readonly WorkerPipe pipe;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<Type, object> capabilities = [];
    private int disposed;
    private volatile bool exited;
    private event Action? Changed;

    internal SceneWorkerProxy(Process process, Stream input, Stream output)
    {
        this.process = process;
        pipe = new(input, output, frame =>
        {
            if (frame.Kind == "changed") Dispatch(Changed);
        });
        process.Exited += (_, _) =>
        {
            exited = true;
            if (Volatile.Read(ref disposed) == 0)
            {
                pipe.Disconnected();
                Dispatch(Exited);
                Dispatch(Dispose);
            }
        };
        process.EnableRaisingEvents = true;
    }

    // 回调可能同步查询发件箱，不能占用接收管道的线程。
    private static void Dispatch(Action? notification)
    {
        if (notification == null) return;
        foreach (Action handler in notification.GetInvocationList())
            ThreadPool.QueueUserWorkItem(_ => { try { handler(); } catch { } });
    }

    internal void Start(Guid token, Startup startup)
    {
        pipe.Send(token, "start", startup);
        var frame = pipe.Receive();
        if (frame.Id != token || frame.Kind != "ready") throw new InvalidDataException("插件工作进程握手失败。");
        var features = frame.Read<Features>();
        Tools = features.Tools;
        if (features.Send) capabilities[typeof(ISceneChatSendRule)] = new SendRule(this);
        if (features.Discussion)
        {
            var discussion = new Discussion(this);
            capabilities[typeof(ISceneMeetingDiscussion)] = discussion;
            capabilities[typeof(ISceneChatDeliveryRule)] = discussion;
        }
        else if (features.Delivery) capabilities[typeof(ISceneChatDeliveryRule)] = new DeliveryRule(this);
        if (features.Web)
        {
            var web = new Web(this);
            capabilities[typeof(ISceneWebEventSource)] = web;
            capabilities[typeof(ISceneOutbox)] = web;
        }
        else if (features.Outbox) capabilities[typeof(ISceneOutbox)] = new Outbox(this);
        if (features.Binary) capabilities[typeof(ISceneBinaryExtension)] = new Binary(this);
    }

    /// <inheritdoc/>
    public IReadOnlyList<SceneTool> Tools { get; private set; } = [];
    /// <inheritdoc/>
    public bool IsAlive => !exited && Volatile.Read(ref disposed) == 0;
    /// <inheritdoc/>
    public event Action? Exited;
    /// <inheritdoc/>
    public object? GetService(Type serviceType) => capabilities.GetValueOrDefault(serviceType);
    /// <inheritdoc/>
    public void Initialize(string root) => throw new InvalidOperationException("插件工作进程已经初始化。");
    /// <inheritdoc/>
    public void Notify(SceneNotice notice) => Call("notify", notice);
    /// <inheritdoc/>
    public object Invoke(SceneContext context, string action, JsonElement input)
    {
        var result = Call("invoke", new ActionInput(action, input), context);
        return result.Kind == "intent" ? result.Read<SceneTransferIntent>() : result.Value;
    }

    private Frame Call(string name, object? value, SceneContext? context = null) =>
        CallAsync(name, value, context, null, CancellationToken.None).GetAwaiter().GetResult();

    private async Task<Frame> CallAsync(string name, object? value, SceneContext? context, Transfer? transfer, CancellationToken ct)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!IsAlive) throw new InvalidOperationException("插件工作进程已退出。");
            var id = Guid.NewGuid();
            var actor = context == null ? null : new Actor(context.Room, context.Generation, context.Actor, context.IsCreator);
            pipe.Send(id, "call", new Request(name, actor, JsonSerializer.SerializeToElement(value, Json)));
            using var cancellation = ct.Register(() =>
            {
                try { pipe.Send(id, "cancel"); }
                catch (Exception error) when (error is IOException or ObjectDisposedException) { }
            });
            return await PumpAsync(id, context, transfer, ct).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    private async Task<Frame> PumpAsync(Guid id, SceneContext? context, Transfer? transfer, CancellationToken ct, bool writing = false)
    {
        ExceptionDispatchInfo? failure = null;
        while (true)
        {
            var frame = await pipe.ReceiveAsync().ConfigureAwait(false);
            if (frame.Id != id) throw new InvalidDataException("插件响应与当前调用不匹配。");
            if (frame.Kind is "argument" or "failed" or "cancelled" or "result" or "intent" or "written")
            {
                failure?.Throw();
                if (frame.Kind == "argument") throw new ArgumentException(frame.Read<string>());
                if (frame.Kind == "failed") throw new InvalidOperationException("插件执行失败。");
                if (frame.Kind == "cancelled") throw new OperationCanceledException(ct);
                if (writing != (frame.Kind == "written")) throw new InvalidDataException("插件提交阶段不匹配。");
                if (frame.Changed) context?.MarkStateChanged();
                return frame;
            }

            // 本地拒绝回调时仍等待工作进程结束本次调用，避免下次请求收到旧响应。
            object? reply;
            try
            {
                failure?.Throw();
                switch (frame.Kind)
                {
                    case "agents" when context != null: reply = context.Agents; break;
                    case "members" when context != null: reply = context.GetMembers(); break;
                    case "message" when context != null: reply = context.ReadPublicMessage(frame.Read<Guid>()); break;
                    case "read" when transfer != null:
                        var buffer = new byte[Math.Min(frame.Read<int>(), 81920)];
                        var count = await transfer.Request.Body.ReadAsync(buffer, ct).ConfigureAwait(false);
                        reply = buffer.AsMemory(0, count);
                        break;
                    case "append" when transfer != null:
                        await transfer.Output.WriteAsync(frame.Read<byte[]>(), ct).ConfigureAwait(false);
                        reply = null;
                        break;
                    case "commit" when transfer != null && !writing:
                        await transfer.Commit(() =>
                        {
                            pipe.Send(id, "write");
                            PumpAsync(id, context, transfer, ct, writing: true).GetAwaiter().GetResult();
                        }).ConfigureAwait(false);
                        reply = null;
                        break;
                    default: throw new InvalidDataException("插件请求了未授权的宿主操作。");
                }
            }
            catch (Exception error)
            {
                failure ??= ExceptionDispatchInfo.Capture(error);
                pipe.Send(id, "rejected");
                continue;
            }
            pipe.Send(id, "answer", reply);
        }
    }

    internal void Abort()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        try { SceneWorker.Stop(process); }
        finally { pipe.Dispose(); }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        gate.Wait();
        try
        {
            if (!exited)
            {
                pipe.Send(Guid.Empty, "stop");
                // 已释放插件的进程中仍可能有第三方前台线程，收到释放回执即可结束进程。
                _ = pipe.Receive();
            }
        }
        catch (IOException) { }
        finally
        {
            gate.Release();
            try { SceneWorker.Stop(process); }
            finally { pipe.Dispose(); }
        }
    }

    private sealed class SendRule(SceneWorkerProxy proxy) : ISceneChatSendRule
    {
        public void ValidateChatSend(SceneContext context, Guid? privateRecipient) =>
            proxy.Call("validate", privateRecipient, context);
    }

    private class DeliveryRule(SceneWorkerProxy proxy) : ISceneChatDeliveryRule
    {
        protected SceneWorkerProxy Proxy => proxy;
        public IReadOnlyList<ChatDeliveryTarget> RouteChat(SceneContext context, ChatRoutingMessage message) =>
            proxy.Call("route", message, context).Read<ChatDeliveryTarget[]>();
    }

    private sealed class Discussion(SceneWorkerProxy owner) : DeliveryRule(owner), ISceneMeetingDiscussion
    {
        public (bool Free, string Notice) ChangeMode(SceneContext context, string? mode)
        {
            var result = Proxy.Call("mode", mode, context).Read<Mode>();
            return (result.Free, result.Notice);
        }

        public string ReplyGuide(Guid task, bool optional) => Proxy.Call("guide", new Guide(task, optional)).Read<string>();
    }

    private class Outbox(SceneWorkerProxy proxy) : ISceneOutbox
    {
        protected SceneWorkerProxy Proxy => proxy;
        public event Action? OutboxChanged
        {
            add => proxy.Changed += value;
            remove => proxy.Changed -= value;
        }
        public IReadOnlyList<SceneDelivery> Pending() => proxy.Call("pending", null).Read<SceneDelivery[]>();
        public void Acknowledge(Guid eventId) => proxy.Call("ack", eventId);
    }

    private sealed class Web(SceneWorkerProxy owner) : Outbox(owner), ISceneWebEventSource
    {
        public IReadOnlyList<SceneWebEvent> PendingWebEvents() => Proxy.Call("web", null).Read<SceneWebEvent[]>();
    }

    private sealed class Transfer(SceneBinaryRequest request, Func<Action, Task> commit)
    {
        internal SceneBinaryRequest Request => request;
        internal Func<Action, Task> Commit => commit;
        internal FileStream? File;
        internal FileStream Output => File ??= CreateOutput();
        private static FileStream CreateOutput()
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.None,
                Options = FileOptions.DeleteOnClose | FileOptions.Asynchronous
            };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            return new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()), options);
        }
    }

    private sealed class Binary(SceneWorkerProxy proxy) : ISceneBinaryExtension
    {
        public async Task<SceneBinaryResult> TransferAsync(SceneContext context, string operation, SceneBinaryRequest request,
            Func<Action, Task> commit, CancellationToken cancellationToken)
        {
            var transfer = new Transfer(request, commit);
            try
            {
                var upload = new Upload(operation, request.Method, request.Parameters, request.ContentType);
                var frame = await proxy.CallAsync("transfer", upload, context, transfer, cancellationToken).ConfigureAwait(false);
                var response = frame.Read<Download>();
                if (response.Body) transfer.Output.Position = 0;
                else transfer.File?.Dispose();
                return new SceneBinaryResult(response.Status, response.Body ? transfer.Output : null, response.ContentType, response.DownloadName);
            }
            catch { transfer.File?.Dispose(); throw; }
        }
    }
}
