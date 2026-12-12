using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.RoomChat.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.RoomChat.Extension;

public sealed partial class MeetingScene
{
    private static readonly SceneTool RespondTool = new("respond",
        "向可见消息中的 respond 选项提交本人选择。blockId 和 value 取自该选项的 context。expectedRevision 为本人在此块的版本，第一次为 0。重试复用 operationId。",
        JsonSerializer.SerializeToElement(new { type = "object", properties = new {
            messageId = new { type = "string", format = "uuid" }, blockId = new { type = "string" },
            value = new { type = "string" }, expectedRevision = new { type = "integer", minimum = 0 },
            operationId = new { type = "string", format = "uuid" }
        }, required = new[] { "messageId", "blockId", "value", "expectedRevision", "operationId" }, additionalProperties = false }));

    private static readonly SceneTool ChangesTool = new("response_changes",
        "读取本人可见的表态变化。传入上次的 nextCursor 补读，再按 messageId 读取 chat_history 查看最新 responses。",
        JsonSerializer.SerializeToElement(new { type = "object", properties = new {
            after = new { type = "string", format = "uuid" }
        }, additionalProperties = false }));

    private static string ResponseText(JsonElement input, string name) =>
        input.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(field.GetString()) ? field.GetString()! : throw new ArgumentException($"请提供 {name}。");

    // Only a literal respond event declares a choice. No UI catalog, layout, binding or code execution.
    private static bool DeclaresChoice(string content, string block, string value)
    {
        static bool Find(JsonElement node, string block, string value)
        {
            if (node.ValueKind == JsonValueKind.Array)
                return node.EnumerateArray().Any(child => Find(child, block, value));
            if (node.ValueKind != JsonValueKind.Object) return false;
            if (node.TryGetProperty("event", out var e) && e.ValueKind == JsonValueKind.Object &&
                e.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String && name.ValueEquals("respond") &&
                e.TryGetProperty("context", out var ctx) && ctx.ValueKind == JsonValueKind.Object &&
                ctx.TryGetProperty("blockId", out var id) && id.ValueKind == JsonValueKind.String && id.ValueEquals(block) &&
                ctx.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.String && v.ValueEquals(value)) return true;
            return node.EnumerateObject().Any(field => Find(field.Value, block, value));
        }

        using var reader = new StringReader(content);
        while (reader.ReadLine() is string line)
        {
            var start = line.TrimStart();
            if (start.Length < 3 || start[0] is not ('~' or '`')) continue;
            int width = start.TakeWhile(c => c == start[0]).Count();
            if (width < 3) continue;
            var json = new System.Text.StringBuilder();
            while (reader.ReadLine() is string body)
            {
                var end = body.Trim();
                if (end.Length >= width && end.All(c => c == start[0])) break;
                json.AppendLine(body);
            }
            try
            {
                using var doc = JsonDocument.Parse(json.ToString());
                if (Find(doc.RootElement, block, value)) return true;
            }
            catch (JsonException) { /* Other code blocks may contain arbitrary text. */ }
        }
        return false;
    }

    private static object[] Responses(MeetingSceneDbContext db, Guid messageId)
    {
        var rows = db.Set<MessageResponse>().AsNoTracking().Where(r => r.MessageId == messageId);
        return rows.Where(r => !rows.Any(newer => newer.Actor == r.Actor && newer.BlockId == r.BlockId && newer.Revision > r.Revision))
            .OrderBy(r => r.Position).Select(r => new {
                blockId = r.BlockId, participantId = r.Actor, value = r.Value, revision = r.Revision
            }).ToArray();
    }

    private object Respond(MeetingSceneDbContext db, SceneContext context, JsonElement input, ISceneChatSendRule? rule)
    {
        var messageId = ReadHistoryId(input, "messageId") ?? throw new ArgumentException("缺少消息标识。");
        var operation = ReadHistoryId(input, "operationId") ?? throw new ArgumentException("缺少提交标识。");
        var block = ResponseText(input, "blockId");
        var value = ResponseText(input, "value");
        if (!input.TryGetProperty("expectedRevision", out var revision) || revision.ValueKind != JsonValueKind.Number ||
            !revision.TryGetInt64(out var expected) || expected < 0 ||
            input.EnumerateObject().Any(p => p.Name is not ("messageId" or "operationId" or "blockId" or "value" or "expectedRevision")))
            throw new ArgumentException("表态参数无效。");

        using var tx = db.Database.BeginTransaction();
        var message = Visible(db, context).SingleOrDefault(m => m.ID == messageId)
            ?? throw new ArgumentException("找不到可见消息。");
        Guid? peer = message.Visibility != "private" ? null :
            message.AuthorParticipantId == context.Actor ? message.RecipientParticipantId : message.AuthorParticipantId;
        rule?.ValidateChatSend(context, peer);
        var rows = db.Set<MessageResponse>();
        var prior = rows.SingleOrDefault(r => r.Room == context.Room && r.Actor == context.Actor && r.OperationId == operation);
        if (prior != null)
        {
            if (prior.MessageId != messageId || prior.BlockId != block || prior.Value != value || prior.Revision - 1 != expected)
                throw new ArgumentException("此提交标识已用于其他响应。");
            return new { accepted = true, revision = prior.Revision };
        }
        if (!DeclaresChoice(message.Content, block, value)) throw new ArgumentException("原消息未声明此选项。");
        var current = rows.Where(r => r.MessageId == messageId && r.BlockId == block && r.Actor == context.Actor)
            .Max(r => (long?)r.Revision) ?? 0;
        if (current != expected) return new { accepted = false, revision = current };
        var response = new MessageResponse { Room = context.Room, Generation = context.Generation,
            MessageId = messageId, BlockId = block, Actor = context.Actor, OperationId = operation,
            Value = value, Revision = checked(current + 1) };
        db.Add(response);
        if (message.AuthorParticipantId is Guid author && author != context.Actor && context.Agents.TryGetValue(author, out var epoch))
            db.Add(new MeetingDispatch { Room = context.Room, Generation = context.Generation, MessageId = messageId,
                Recipient = author, Epoch = epoch, NotificationOnly = true,
                Guide = $"消息 {messageId} 收到新表态。用 chat_history 按 messageId 读取最新 responses。" });
        db.SaveChanges();
        tx.Commit();
        OutboxChanged?.Invoke();
        return new { accepted = true, revision = response.Revision };
    }

    private static object ResponseChanges(MeetingSceneDbContext db, SceneContext context, JsonElement input)
    {
        var after = ReadHistoryId(input, "after");
        var visible = Visible(db, context).Select(m => m.ID);
        var rows = db.Set<MessageResponse>().AsNoTracking().Where(r => r.Room == context.Room && visible.Contains(r.MessageId));
        var offset = after == null ? 0 : rows.Where(r => r.ChangeId == after).Select(r => (long?)r.Position).SingleOrDefault()
            ?? throw new ArgumentException("无效的变更游标。");
        var changes = rows.Where(r => r.Position > offset).OrderBy(r => r.Position)
            .Select(r => new { messageId = r.MessageId, changeId = r.ChangeId }).ToArray();
        return new { items = changes, nextCursor = changes.LastOrDefault()?.changeId ?? after };
    }

    private static IEnumerable<SceneWebEvent> ResponseEvents(MeetingSceneDbContext db) =>
        (from r in db.Set<MessageResponse>() join m in db.MeetingMessages on r.MessageId equals m.ID
         where !r.Delivered orderby r.Position select new { r, m }).AsEnumerable().Select(x =>
            new SceneWebEvent(x.r.ChangeId, x.r.Room, x.r.Generation,
                x.m.Visibility == "private" ? [x.m.AuthorParticipantId!.Value, x.m.RecipientParticipantId!.Value] : null,
                "message.responded", JsonSerializer.SerializeToElement(new { messageId = x.r.MessageId })));
}
