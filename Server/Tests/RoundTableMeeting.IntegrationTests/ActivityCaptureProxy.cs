using Microsoft.AspNetCore.SignalR;

namespace RoundTableMeeting.IntegrationTests;

internal sealed class ActivityCaptureProxy : IClientProxy
{
    public bool FailNext { get; set; }
    public List<(string Method, object?[] Args)> Messages { get; } = [];
    public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
    {
        if (FailNext) { FailNext = false; throw new IOException("Injected lost activity notification."); }
        Messages.Add((method, args));
        return Task.CompletedTask;
    }
}
