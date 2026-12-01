using RoundTableMeeting.Abstraction.Services;

namespace RoundTableMeeting.Hosting;

/// <summary>Explicit local maintenance invocation; never starts web or MCP listeners. 消息事件维护。</summary>
public static class MessageEventMaintenance
{
    /// <summary>尝试执行与启动参数对应的维护命令。</summary>
    /// <param name="args">启动参数。</param>
    /// <param name="services">用于解析服务的依赖注入容器。</param>
    /// <returns>成功完成尝试执行与启动参数对应的维护命令时为 true。</returns>
    public static async Task<bool> TryRunAsync(string[] args, IServiceProvider services)
    {
        const string prefix = "--resume-message-event=";
        var requested = args.Where(argument => argument.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        if (requested.Length == 0) return false;
        if (requested.Length != 1 || !Guid.TryParse(requested[0][prefix.Length..], out var deliveryId) || deliveryId == Guid.Empty)
            throw new ArgumentException("Supply one --resume-message-event=<delivery-id> argument.", nameof(args));
        await using var scope = services.CreateAsyncScope();
        var resumed = await scope.ServiceProvider.GetRequiredService<IMessageEventRecoveryService>().ResumeAsync(deliveryId);
        if (!resumed) throw new InvalidOperationException("The delivery is not suspended in an active meeting.");
        return true;
    }
}
