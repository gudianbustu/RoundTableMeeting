using System.Text.Json;
using RoundTableMeeting.Scene.Sdk;
using Soup.Extension;
using Xunit;

namespace Soup.Tests;

public sealed class SceneTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("soup-");
    private readonly Guid room = Guid.NewGuid(), generation = Guid.NewGuid();
    private readonly Guid host = Guid.NewGuid(), player = Guid.NewGuid(), observer = Guid.NewGuid();
    private readonly SoupScene scene = new();

    public SceneTests() => scene.Initialize(root.FullName);
    public void Dispose() { scene.Dispose(); root.Delete(true); }

    private SceneContext Context(Guid actor) => new(room, generation, actor,
        () => new Dictionary<Guid,long> { [host] = 3, [player] = 4 }, actor == observer) { GetMembers = () => [] };

    private JsonElement Call(Guid actor, string name, object data) => JsonSerializer.SerializeToElement(
        scene.Invoke(Context(actor), "soup_" + name, JsonSerializer.SerializeToElement(data)), JsonSerializerOptions.Web);
    private JsonElement Read(Guid actor) => Call(actor, "state", new { });
    private Dictionary<string,object> Input(Guid actor, object? data = null)
    {
        var state = Read(actor);
        var input = new Dictionary<string,object>
        {
            ["operationId"] = Guid.NewGuid(), ["roundId"] = state.GetProperty("roundId"),
            ["turnId"] = state.GetProperty("turnId")
        };
        foreach (var field in JsonSerializer.SerializeToElement(data ?? new { }).EnumerateObject())
            input.Add(field.Name, field.Value);
        return input;
    }
    private JsonElement Do(Guid actor, string name, object? data = null) => Call(actor, name, Input(actor, data));
    private void Start(bool extra = false)
    {
        Do(host, "host");
        Do(player, "join");
        if (extra) Do(observer, "join");
        Do(host, "prepare", new { title = "night", story = "question", truth = "SECRET" });
        Do(host, "start");
    }
    private SceneDelivery TaskFor(Guid actor)
    {
        var pending = Assert.Single(scene.Pending(), e => e.Purpose == SceneDeliveryPurpose.ActionRequired);
        Assert.Equal(actor, pending.Recipient);
        Assert.DoesNotContain("SECRET", pending.Guide);
        return pending;
    }

    [Fact]
    public void RolesAndPrivateVerdicts()
    {
        Start();
        Assert.DoesNotContain("SECRET", Read(observer).GetRawText());
        Assert.Throws<ArgumentException>(() => Do(observer, "ask", new {text="test"}));
        Do(player, "solve", new {text="PRIVATE"});
        Assert.DoesNotContain("PRIVATE", Read(observer).GetRawText());
        Assert.Contains("PRIVATE", Read(host).GetRawText());
        Do(host, "judge", new {verdict="继续推理", feedback="HINT"});
        Assert.DoesNotContain("HINT", Read(observer).GetRawText());
        Assert.Contains("HINT", Read(player).GetRawText());
        Do(player, "solve", new {text="WIN"});
        Do(host, "judge", new {verdict="成立"});
        var result = Read(observer).GetRawText();
        Assert.Contains("WIN", result);
        Assert.Contains("SECRET", result);
        Assert.DoesNotContain("PRIVATE", result);
        Do(host, "reset");
        Assert.DoesNotContain("SECRET", Read(host).GetRawText());
    }

    [Fact]
    public void DeliverySurvivesRestartWithoutCompletingTurn()
    {
        Start();
        var eventId = TaskFor(player).Id;
        using var restored = new SoupScene();
        restored.Initialize(root.FullName);
        Assert.Contains(restored.Pending(), e => e.Id == eventId);
        restored.Acknowledge(eventId);
        Assert.Equal(player, Read(player).GetProperty("responsible").GetGuid());
        var request = Input(player, new {text="Q"});
        Call(player, "ask", request);
        var pending = TaskFor(host);
        Call(player, "ask", request);
        Assert.Equal(pending.Id, TaskFor(host).Id);
        request["text"] = "other";
        Assert.Throws<ArgumentException>(() => Call(player, "ask", request));
        Assert.Single(Read(host).GetProperty("questions").EnumerateArray());
        Do(host, "answer", new {answer="改问", reason="ambiguous"});
        TaskFor(player);
        Do(player, "ask", new {text="Q2"});
        Do(host, "answer", new {answer="无关"});
        Assert.Throws<ArgumentException>(() => Do(host, "pin", new {question=2}));
    }

    [Fact]
    public void OneActionPerTurnAndStableGuessReferences()
    {
        Start(true);
        var prior = Input(player);
        Do(player, "guess", new {text="idea"});
        Do(player, "ask", new {text="Q"});
        Do(host, "answer", new {answer="否"});
        Do(host, "pin", new {question=1,guess=1});
        Do(observer, "pass");
        Assert.Throws<ArgumentException>(()=>Call(player, "pass", prior));
        Assert.Equal(1, Read(observer).GetProperty("guesses")[0].GetProperty("source").GetInt32());
        var old = Input(host);
        Do(host, "reveal");
        Do(host, "reset");
        Assert.Throws<ArgumentException>(()=>Call(host,"host",old));
    }

    [Fact]
    public void LeaveAndReturnRestoresProgress()
    {
        Start();
        scene.Notify(new("memberLeft",room,generation,host));
        Assert.True(Read(player).GetProperty("paused").GetBoolean());
        Assert.Throws<ArgumentException>(()=>Do(player,"pass"));
        scene.Notify(new("memberJoined",room,generation,host));
        TaskFor(player);
        scene.Notify(new("memberLeft",room,generation,player));
        Assert.True(Read(host).GetProperty("paused").GetBoolean());
        scene.Notify(new("memberJoined",room,generation,player) { Agents = new Dictionary<Guid,long>{{player,7}} });
        Assert.Equal(7, TaskFor(player).Epoch);
    }

    [Fact]
    public void RacingSubmissionsCommitOnce()
    {
        Start();
        var a = Input(player, new {text="A"});
        var b = Input(player, new {text="B"});
        int wins = 0;
        Parallel.ForEach(new[] {a,b}, input =>
        {
            try { Call(player, "ask",input); Interlocked.Increment(ref wins); }
            catch (ArgumentException) { }
        });
        Assert.Equal(1,wins);
        Assert.Single(Read(host).GetProperty("questions").EnumerateArray());
    }
}
