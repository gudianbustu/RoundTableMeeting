using System.IO.Pipelines;
using Microsoft.AspNetCore.Http.Features;

namespace RoundTableMeeting.Hosting;

/// <summary>在 MCP POST 的空闲 SSE 响应中发送注释，保持 HTTP 客户端的读取计时器活跃。</summary>
/// <param name="next">实际处理 MCP 协议的请求委托。</param>
public sealed class McpPostKeepAliveMiddleware(RequestDelegate next)
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private static readonly byte[] Comment = ": keep-alive\n\n"u8.ToArray();

    /// <summary>透传协议响应，确保注释与 SDK 的响应内容由同一写入方按序发送。</summary>
    /// <param name="context">当前请求及其断开信号。</param>
    /// <returns>响应转发完成的任务。</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        if (!HttpMethods.IsPost(context.Request.Method) || context.Request.Path != "/mcp")
        {
            await next(context);
            return;
        }

        var original = context.Features.GetRequiredFeature<IHttpResponseBodyFeature>();
        var pipe = new Pipe();
        using var timer = new Timer(_ => pipe.Reader.CancelPendingRead());
        var buffered = new ForwardingBody(new HeaderFlushingWriter(pipe.Writer, original, context.Response, timer), original);
        context.Features.Set<IHttpResponseBodyFeature>(buffered);
        var forwarding = ForwardAsync(context, pipe.Reader, original.Stream);
        try
        {
            await next(context);
        }
        finally
        {
            await pipe.Writer.CompleteAsync();
            try { await forwarding; }
            finally { context.Features.Set(original); }
        }
    }

    private sealed class ForwardingBody(PipeWriter writer, IHttpResponseBodyFeature original)
        : StreamResponseBodyFeature(writer.AsStream(leaveOpen: true)), IHttpResponseBodyFeature
    {
        PipeWriter IHttpResponseBodyFeature.Writer => writer;
        public override Task StartAsync(CancellationToken cancellationToken = default) => original.StartAsync(cancellationToken);
        public override void DisableBuffering() => original.DisableBuffering();
    }

    // SDK 可用零字节 Flush 建立 SSE 响应；内存管道不会把这种刷新传给 Kestrel。
    private sealed class HeaderFlushingWriter(PipeWriter inner, IHttpResponseBodyFeature original, HttpResponse response, Timer timer) : PipeWriter
    {
        private bool firstFlush = true;

        public override bool CanGetUnflushedBytes => inner.CanGetUnflushedBytes;
        public override long UnflushedBytes => inner.UnflushedBytes;
        public override void Advance(int bytes) => inner.Advance(bytes);
        public override Memory<byte> GetMemory(int sizeHint = 0) => inner.GetMemory(sizeHint);
        public override Span<byte> GetSpan(int sizeHint = 0) => inner.GetSpan(sizeHint);
        public override void CancelPendingFlush() => inner.CancelPendingFlush();
        public override void Complete(Exception? exception = null) => inner.Complete(exception);
        public override async ValueTask<FlushResult> FlushAsync(CancellationToken cancellationToken = default)
        {
            if (firstFlush)
            {
                firstFlush = false;
                await original.StartAsync(cancellationToken);
                if (response.StatusCode == StatusCodes.Status200OK && IsEventStream(response))
                {
                    // 此时管道中的业务字节尚未发布。在首帧前发送一个完整注释，立即建立流。
                    await original.Stream.WriteAsync(Comment, cancellationToken);
                    await original.Stream.FlushAsync(cancellationToken);
                    timer.Change(Interval, Interval);
                }
            }
            return await inner.FlushAsync(cancellationToken);
        }
    }

    private static bool IsEventStream(HttpResponse response) =>
        response.ContentType?.StartsWith("text/event-stream", StringComparison.OrdinalIgnoreCase) == true;

    private static async Task ForwardAsync(HttpContext context, PipeReader reader, Stream output)
    {
        var ct = context.RequestAborted;
        var boundary = true;
        uint suffix = 0;
        Exception? failure = null;
        try
        {
            while (true)
            {
                var read = await reader.ReadAsync(ct);
                var bytes = read.Buffer;
                if (!bytes.IsEmpty)
                {
                    foreach (var segment in bytes)
                        await output.WriteAsync(segment, ct);
                    await output.FlushAsync(ct);
                    // 仅检查结尾，并保留跨分片的换行，避免在未完成的 SSE 事件内插入注释。
                    foreach (var segment in bytes.Slice(Math.Max(0, bytes.Length - 4)))
                        foreach (var value in segment.Span)
                            suffix = (suffix << 8) | value;
                    boundary = (suffix & 0xffff) == 0x0a0a || (suffix & 0xffffff) == 0x0a0d0a;
                }
                else if (read.IsCanceled && !read.IsCompleted && boundary && context.Response.HasStarted &&
                    IsEventStream(context.Response))
                {
                    await output.WriteAsync(Comment, ct);
                    await output.FlushAsync(ct);
                }
                reader.AdvanceTo(bytes.End);
                if (read.IsCompleted) break;
            }
        }
        catch (Exception error) { failure = error; throw; }
        finally { await reader.CompleteAsync(failure); }
    }
}
