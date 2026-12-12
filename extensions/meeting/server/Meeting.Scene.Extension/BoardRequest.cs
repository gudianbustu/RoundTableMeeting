using System.Text.Json;
using System.Text.Json.Serialization;
using RoundTableMeeting.Scene.Sdk;

namespace Meeting.Scene.Extension;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record BoardRequest(Guid OperationId, string Kind, long? ExpectedRevision, Guid? Id,
    Guid? MessageId, string? Text, string? Criteria, Guid? Assignee, Guid[]? Dependencies)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static BoardRequest Parse(JsonElement input)
    {
        try
        {
            var r = input.Deserialize<BoardRequest>(Json);
            if (r == null || r.OperationId == Guid.Empty || string.IsNullOrEmpty(r.Kind) ||
                r.ExpectedRevision is null or < 0 ||
                (r.Kind == "excerpt" ? r.MessageId == null || r.ExpectedRevision != 0 : r.Id == null))
                throw new ArgumentException("请提供操作标识、目标和预期版本。");
            return r;
        }
        catch (JsonException) { throw new ArgumentException("白板参数无效。"); }
    }

    public static readonly SceneTool[] Tools = [
        new("board_read", "读取本房间白板的议题、原话、观点、决议和任务。写入前使用目标的 revision。",
            JsonSerializer.SerializeToElement(new {type="object",properties=new {},additionalProperties=false})),
        new("board_update", """
            每次新操作生成 operationId，重试复用原请求。excerpt 用公屏 messageId、标题 text 和 expectedRevision=0。
            其他操作传 id、expectedRevision。以议题为目标：comment 补充观点，object 提异议，draft 起草决议，
            confirm 创建者确认，task 用 text、criteria 和可选的 dependencies 任务 ID 数组创建任务。
            以任务为目标：claim 本人认领，assign 创建者指定 assignee 成员 ID，progress 记进度，block 说明阻塞，
            resume 恢复，submit 提交成果，accept 创建者验收，return 创建者退回。说明和成果使用 text。
            accepted=false 时请查看当前 item 并重新判断，不要自动重试。
            """, JsonSerializer.SerializeToElement(new {
                type="object", additionalProperties=false, required=new[]{"operationId","kind","expectedRevision"},
                properties=new {
                    operationId=Uuid(), id=Uuid(), messageId=Uuid(), assignee=Uuid(),
                    expectedRevision=new {type="integer"}, text=new {type="string"}, criteria=new {type="string"},
                    dependencies=new {type="array", items=Uuid()},
                    kind=new {type="string", @enum=new[]{"excerpt","comment","object","draft","confirm","task",
                        "claim","assign","progress","block","resume","submit","accept","return"}}
                }
            }))
    ];
    private static object Uuid() => new {type="string", format="uuid"};
}
