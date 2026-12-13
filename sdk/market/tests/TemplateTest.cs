#:project ../../../Server/RoundTableMeeting.Scene.Sdk/RoundTableMeeting.Scene.Sdk.csproj
#:property PublishAot=false
using System.IO.Compression;
using System.Runtime.Loader;
using System.Text.Json;
using RoundTableMeeting.Scene.Sdk;

// 测试仅执行本用例生成的示例插件，发布工具本身不会执行待打包代码。
using var zip = ZipFile.OpenRead(args.Single());
using var stream = new MemoryStream();
using (var input = zip.GetEntry("server/Starter.dll")!.Open()) input.CopyTo(stream);
stream.Position = 0;
var assembly = AssemblyLoadContext.Default.LoadFromStream(stream);
var type = assembly.ExportedTypes.Single(t => typeof(ISceneExtension).IsAssignableFrom(t));
using var scene = (ISceneExtension)Activator.CreateInstance(type)!;
var actor = Guid.NewGuid();
var context = new SceneContext(Guid.NewGuid(), Guid.NewGuid(), actor, () => new Dictionary<Guid, long>(), true)
{
    GetMembers = () => [new SceneMember(actor, "小圆", SceneMemberType.Human)]
};
scene.Initialize(Environment.CurrentDirectory);
var response = scene.Invoke(context, scene.Tools.Single().Name, JsonSerializer.SerializeToElement(new { }));
if (JsonSerializer.SerializeToElement(response).GetProperty("message").GetString() != "你好，小圆！")
    throw new InvalidDataException("未收到示例场景的问候语。");
