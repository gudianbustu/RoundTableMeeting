using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.Market.Worker;

/// <summary>进程间双向匿名管道。读取线程独立于业务调用，允许异步唤醒和取消。</summary>
internal sealed class WorkerPipe : IDisposable
{
    internal sealed record Frame(Guid Id, string Kind, JsonElement Value, bool Changed = false)
    {
        internal T Read<T>() => Value.Deserialize<T>(Json)!;
    }

    internal sealed record Actor(Guid Room, Guid Generation, Guid Member, bool Creator);
    internal sealed record Request(string Operation, Actor? Actor, JsonElement Input);
    internal sealed record Startup(string Directory, string Server);
    internal sealed record Features(SceneTool[] Tools, bool Send, bool Delivery, bool Discussion, bool Outbox, bool Web, bool Binary);
    internal sealed record ActionInput(string Action, JsonElement Input);
    internal sealed record Guide(Guid Task, bool Optional);
    internal sealed record Mode(bool Free, string Notice);
    internal sealed record Upload(string Operation, string Method, IReadOnlyDictionary<string, string> Parameters, string? ContentType);
    internal sealed record Download(int Status, bool Body, string ContentType, string? DownloadName);

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    private readonly Channel<Frame> frames = Channel.CreateUnbounded<Frame>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
    private readonly StreamReader reader;
    private readonly StreamWriter writer;
    private readonly Lock writeGate = new();

    internal WorkerPipe(Stream input, Stream output, Action<Frame> signal)
    {
        reader = new(input, Encoding.UTF8, detectEncodingFromByteOrderMarks: false);
        writer = new(output, new UTF8Encoding(false)) { AutoFlush = true };
        _ = Task.Factory.StartNew(() =>
        {
            try
            {
                while (reader.ReadLine() is string line)
                {
                    var frame = JsonSerializer.Deserialize<Frame>(line, Json) ?? throw new InvalidDataException();
                    if (frame.Kind is "changed" or "cancel") signal(frame);
                    else if (!frames.Writer.TryWrite(frame)) break;
                }
            }
            catch (Exception ex) { frames.Writer.TryComplete(ex); }
            finally { frames.Writer.TryComplete(); }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    internal async ValueTask<Frame> ReceiveAsync()
    {
        try { return await frames.Reader.ReadAsync().ConfigureAwait(false); }
        catch (ChannelClosedException ex) { throw new IOException("插件工作进程连接已关闭。", ex); }
    }

    internal Frame Receive() => ReceiveAsync().AsTask().GetAwaiter().GetResult();

    // 即使第三方又启动了子进程并继承了管道句柄，主工作进程退出也要唤醒等待者。
    internal void Disconnected() => frames.Writer.TryComplete();

    internal void Send(Guid id, string kind, object? value = null, bool changed = false)
    {
        var payload = value is JsonElement element ? element : JsonSerializer.SerializeToElement(value, Json);
        var encoded = JsonSerializer.Serialize(new Frame(id, kind, payload, changed), Json);
        lock (writeGate) writer.WriteLine(encoded);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Disconnected();
        try { lock (writeGate) writer.Dispose(); }
        catch (IOException) { }
        reader.Dispose();
    }
}
