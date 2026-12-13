using System.Diagnostics;
using System.IO.Pipes;
using Runtime = System.Runtime.InteropServices.RuntimeEnvironment;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.Market.Worker;

/// <summary>每个市场插件使用独立的宿主子进程和一对继承的匿名管道。</summary>
internal static class SceneWorker
{
    private static readonly Lock LaunchGate = new();

    internal static ISceneExtension Launch(string directory, string serverPath)
    {
        var host = Path.GetFullPath(Path.Combine(Runtime.GetRuntimeDirectory(), "..", "..", "..",
            OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
        var start = new ProcessStartInfo(host)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = AppContext.BaseDirectory
        };
        // 不把站点连接字符串、令牌或注入运行时的环境变量带入插件。
        start.Environment.Clear();
        foreach (var key in new[] { "PATH", "SystemRoot", "TEMP", "TMP", "TMPDIR", "HOME", "USERPROFILE", "LANG", "TZ" })
            if (Environment.GetEnvironmentVariable(key) is { } value) start.Environment[key] = value;
        AnonymousPipeServerStream? input = null, output = null;
        Process? process = null;
        SceneWorkerProxy? proxy = null;
        try
        {
            // 并行启动时避免子进程继承同批其他插件的客户端句柄。
            lock (LaunchGate)
            {
                input = new(PipeDirection.In, HandleInheritability.Inheritable);
                output = new(PipeDirection.Out, HandleInheritability.Inheritable);
                start.ArgumentList.Add(typeof(SceneWorker).Assembly.Location);
                start.ArgumentList.Add("--scene-worker");
                start.ArgumentList.Add(output.GetClientHandleAsString());
                start.ArgumentList.Add(input.GetClientHandleAsString());
                start.ArgumentList.Add(Environment.ProcessId.ToString());
                process = Process.Start(start) ?? throw new InvalidOperationException("无法启动插件工作进程。");
                input.DisposeLocalCopyOfClientHandle();
                output.DisposeLocalCopyOfClientHandle();
            }
            _ = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
            _ = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            var token = Guid.NewGuid();
            process.StandardInput.WriteLine(token.ToString("N"));
            process.StandardInput.Close();
            proxy = new SceneWorkerProxy(process, input, output);
            proxy.Start(token, new(Path.GetFullPath(directory), Path.GetFullPath(serverPath)));
            return proxy;
        }
        catch
        {
            if (proxy != null) proxy.Abort();
            else
            {
                if (process != null) Stop(process);
                input?.Dispose();
                output?.Dispose();
            }
            throw;
        }
    }

    internal static int Run(string[] args)
    {
        if (args is not ["--scene-worker", var read, var write, var owner] ||
            !long.TryParse(read, out var r) || !long.TryParse(write, out var w) || r <= 2 || w <= 2 || r == w ||
            !int.TryParse(owner, out var pid) || pid <= 0 || pid == Environment.ProcessId || !Console.IsInputRedirected)
            return 2;
        try
        {
            using var parent = Process.GetProcessById(pid);
            parent.Exited += (_, _) => Environment.Exit(0);
            parent.EnableRaisingEvents = true;
            if (!Guid.TryParseExact(Console.ReadLine(), "N", out var token) || token == Guid.Empty) return 2;
            using var input = new AnonymousPipeClientStream(PipeDirection.In, read);
            using var output = new AnonymousPipeClientStream(PipeDirection.Out, write);
            return new SceneWorkerSession().Run(input, output, token);
        }
        catch { return 1; }
    }

    internal static void Stop(Process process)
    {
        try
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) when (process.HasExited) { }
            process.WaitForExit();
        }
        finally { process.Dispose(); }
    }
}
