using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Repository.Sqlite.Database;
using static RoundTableMeeting.IntegrationTests.MeetingHttpTestHelpers;

namespace RoundTableMeeting.IntegrationTests;

public sealed class SceneLifecycleTests
{
    [Fact]
    public async Task RestartDeliversFailedChangesInOrderWithoutReplayingSuccessfulOnes()
    {
        var ct = TestContext.Current.CancellationToken;
        using var database = new TestApplicationFactory();
        using (var first = new TestApplicationFactory(database.DatabasePath))
        {
            first.Scene.RejectChanges = true;
            using var client = first.CreateClient();
            await LoginAsync(client, "alice", "test-password-alice");
            await CreateMeetingAsync(client, "交接恢复");
            await using var scope = first.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
            Assert.Equal(2, await db.SceneChanges.CountAsync(ct));
            Assert.Equal(0, await db.Database.SqlQueryRaw<int>(
                "SELECT COUNT(*) AS Value FROM sqlite_master WHERE name IN ('WebEventTargets','WebEventSubscriptions')").SingleAsync(ct));
        }
        using (var second = new TestApplicationFactory(database.DatabasePath))
        {
            await using var scope = second.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            while (await db.SceneChanges.AnyAsync(timeout.Token)) await Task.Delay(20, timeout.Token);
            Assert.Equal(["enter", "memberJoined"], second.Scene.Notices.Select(notice => notice.Kind));
        }
        using var third = new TestApplicationFactory(database.DatabasePath);
        using var browser = third.CreateClient();
        await LoginAsync(browser, "alice", "test-password-alice");
        Assert.Empty(third.Scene.Notices);
    }

    [Fact]
    public async Task SceneCallDoesNotHoldCoreWriterAndSwitchFencesOldGeneration()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient();
        await LoginAsync(client, "alice", "test-password-alice");
        var meeting = await CreateMeetingAsync(client, "切换");
        client.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RoundTableMeetingDbContext>();
        var state = await db.Set<RoomScene>().SingleAsync(ct);
        var path = $"/api/rooms/{meeting.MeetingId}/scene";
        var old = $"{path}/meeting/{state.Generation}/read";
        using var release = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        factory.Scene.OnInvoke = context =>
        {
            Assert.Same(context.GetMembers(), context.GetMembers());
            started.SetResult();
            release.Wait(ct);
        };
        var call = client.PostAsJsonAsync(old, new { }, ct);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        Task<HttpResponseMessage> change;
        try
        {
            await using (var writer = await db.Database.BeginTransactionAsync(ct))
                await writer.RollbackAsync(ct);
            change = client.PutAsJsonAsync(path, new { id = "other" }, ct);
            Assert.False(change.IsCompleted);
        }
        finally { release.Set(); }
        (await call).EnsureSuccessStatusCode();
        (await change).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(old, new { }, ct)).StatusCode);
        Assert.Contains(factory.Scene.Notices, notice => notice.Kind == "exit");
    }
}
