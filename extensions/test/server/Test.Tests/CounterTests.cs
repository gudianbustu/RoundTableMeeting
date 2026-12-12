using Test.Extension;
using RoundTableMeeting.Scene.Sdk;
using System.Text.Json;
using Xunit;

namespace Test.Tests;

public sealed class CounterTests
{
    [Fact]
    public void RoomsAndInstallationsKeepIndependentStateAndReceipts()
    {
        var debug = Directory.CreateTempSubdirectory();
        var publish = Directory.CreateTempSubdirectory();
        try
        {
            var room = Guid.NewGuid();
            var member = Guid.NewGuid();
            var context = new SceneContext(room, Guid.NewGuid(), Guid.NewGuid(), () => new Dictionary<Guid,long> { [member] = 3 }, IsCreator: false) { GetMembers = () => [] };
            var input = JsonSerializer.SerializeToElement(new { operationId = Guid.NewGuid(), recipient = member });
            using var counter = Open(debug.FullName);
            counter.Notify(new("enter", room, context.Generation, null) { Agents = context.Agents });
            var welcome = Assert.Single(counter.Pending());
            Assert.Contains("test_read", welcome.Guide);
            counter.Acknowledge(welcome.Id);
            Assert.Throws<ArgumentException>(() => counter.Invoke(context with { GetAgents = () => new Dictionary<Guid,long>() }, "increment", input));
            Parallel.For(0, 5, _ => counter.Invoke(context, "increment", input));
            var first = Assert.Single(counter.Pending());
            Assert.Equal(member, first.Recipient);
            Assert.Equal(3, first.Epoch);
            using var restart = Open(debug.FullName);
            Assert.Equivalent(first, Assert.Single(restart.Pending()), strict: true);
            restart.Acknowledge(first.Id);
            restart.Acknowledge(first.Id);
            Assert.Empty(counter.Pending());
            Assert.Equal(1, Read(counter, context));
            Assert.Equal(0, Read(counter, context with { Room = Guid.NewGuid() }));
            using var other = Open(publish.FullName);
            Assert.Equal(0, Read(other, context));
            other.Invoke(context, "increment", input);
            other.Notify(new("exit",room,context.Generation,null));
            Assert.Equal(1, Read(other,context));
            other.Notify(new("roomDeleted",room,context.Generation,null));
            Assert.Empty(other.Pending());
            Assert.Equal(0, Read(other,context));
            Assert.Equal(1, Read(counter,context));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            debug.Delete(true);
            publish.Delete(true);
        }
    }

    private static CounterScene Open(string root)
    {
        var scene = new CounterScene();
        scene.Initialize(root);
        return scene;
    }

    private static long Read(CounterScene extension, SceneContext context) =>
        JsonSerializer.SerializeToElement(extension.Invoke(context, "test_read", default)).GetProperty("value").GetInt64();
}
