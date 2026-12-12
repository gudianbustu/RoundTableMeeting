using System.Text.Json;
using Meeting.Scene.Extension;
using RoundTableMeeting.Scene.Sdk;

namespace Meeting.Scene.Tests;

public sealed class BoardTests
{
    [Fact]
    public async Task ConcurrentClaimsKeepOneOwnerAndRetainTheOriginalReceipt()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            Guid human = Guid.NewGuid(), agent = Guid.NewGuid(), message = Guid.NewGuid();
            var host = new SceneContext(Guid.NewGuid(), Guid.NewGuid(), human, () => new Dictionary<Guid,long>{{agent,1}}, true)
            {
                GetMembers = () => [new(human, "甲", SceneMemberType.Human),new(agent, "乙", SceneMemberType.Agent)],
                ReadPublicMessage = id => id == message ? new("乙", "原始发言") : null
            };
            var guest = host with { Actor=agent, IsCreator=false };
            using var scene = new DefaultMeeting();
            scene.Initialize(root.FullName);
            JsonElement Call(SceneContext ctx, object? request = null) => JsonSerializer.SerializeToElement(
                scene.Invoke(ctx, request == null ? "board_read" : "board_update", JsonSerializer.SerializeToElement(request)),
                JsonSerializerOptions.Web);
            Guid Create(object request) => Call(host,request).GetProperty("item").GetProperty("id").GetGuid();
            Assert.Throws<ArgumentException>(()=>Call(guest,new {kind="excerpt",messageId=Guid.NewGuid(),
                text="伪造",expectedRevision=0,operationId=Guid.NewGuid()}));
            var topic = Create(new {kind="excerpt",messageId=message,text="议题",expectedRevision=0,operationId=Guid.NewGuid()});
            Call(guest,new {kind="object",id=topic,text="异议",expectedRevision=1,operationId=Guid.NewGuid()});
            Call(guest,new {kind="draft",id=topic,text="草案",expectedRevision=2,operationId=Guid.NewGuid()});
            var confirm = new {kind="confirm",id=topic,expectedRevision=3,operationId=Guid.NewGuid()};
            Assert.Throws<ArgumentException>(()=>Call(guest,confirm));
            Call(host,confirm);
            var first = Create(new {kind="task",id=topic,expectedRevision=4,text="执行",criteria="通过",
                operationId=Guid.NewGuid()});
            var next = Create(new {kind="task",id=topic,expectedRevision=5,text="复核",criteria="确认",
                dependencies=new[]{first},operationId=Guid.NewGuid()});
            var claim = new {kind="claim",id=first,expectedRevision=1,operationId=Guid.NewGuid()};
            Assert.Throws<ArgumentException>(()=>Call(guest,claim with { id=next }));
            var attempts = await Task.WhenAll(new[]{host,guest}.Select(ctx=>Task.Run(()=>(ctx,result:Call(ctx,claim)))));
            var winner = Assert.Single(attempts,x=>x.result.GetProperty("accepted").GetBoolean());
            var loser = Assert.Single(attempts,x=>!x.result.GetProperty("accepted").GetBoolean());
            Assert.Equal(winner.ctx.Actor,loser.result.GetProperty("item").GetProperty("owner").GetGuid());
            Assert.Throws<ArgumentException>(()=>Call(loser.ctx,new {kind="submit",id=first,expectedRevision=2,
                text="冒领",operationId=Guid.NewGuid()}));
            Call(host,new {kind="assign",id=first,expectedRevision=2,assignee=agent,operationId=Guid.NewGuid()});
            Assert.True(JsonElement.DeepEquals(winner.result,Call(winner.ctx,claim)));
            Assert.Throws<ArgumentException>(()=>Call(winner.ctx,claim with { id=next }));
            int revision=3;
            foreach (string kind in new[]{"block","resume","progress","submit","return","submit","accept"})
                Assert.True(Call(kind is "return" or "accept" ? host : guest,
                    new {kind,id=first,expectedRevision=revision++,operationId=Guid.NewGuid(),text="说明"})
                    .GetProperty("accepted").GetBoolean());
            Call(host,claim with { id=next, operationId=Guid.NewGuid() });
            scene.Initialize(root.FullName);
            var read = Call(host with { Generation=Guid.NewGuid() });
            Assert.Equal("done",read.GetProperty("tasks")[0].GetProperty("state").GetString());
            Assert.Equal("异议",read.GetProperty("topics")[0].GetProperty("notes")[1].GetProperty("text").GetString());
            Assert.Equal(0,Call(host with { Room=Guid.NewGuid() }).GetProperty("topics").GetArrayLength());
            scene.Notify(new("roomDeleted",host.Room,host.Generation,null));
            Assert.Equal(0,Call(host).GetProperty("tasks").GetArrayLength());
        }
        finally { root.Delete(true); }
    }
}
