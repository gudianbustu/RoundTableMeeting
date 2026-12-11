using System.Text.Json;
using RoundTableMeeting.RoomChat.Abstraction.Attachments;
using RoundTableMeeting.RoomChat.Domain.Entities;
using RoundTableMeeting.RoomChat.Repository.Sqlite.Attachments;
using RoundTableMeeting.RoomChat.Repository.Sqlite.Database;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.RoomChat.Extension;

public sealed partial class MeetingScene
{
    private LocalAttachmentStore files = null!;
    private static long ReadLimit(string root)
    {
        var path = Path.Combine(root,"extension.json");
        if (!File.Exists(path)) return 100_000_000;
        using var manifest = JsonDocument.Parse(File.ReadAllText(path));
        if (!manifest.RootElement.TryGetProperty("maxFileBytes",out var value)) return 100_000_000;
        return value.TryGetInt64(out var bytes) && bytes > 0 ? bytes : throw new InvalidDataException("maxFileBytes 必须为正整数。");
    }

    private static Guid[] AttachmentIds(JsonElement input)
    {
        if (!input.TryGetProperty("attachmentIds",out var ids)) return [];
        if (ids.ValueKind != JsonValueKind.Array) throw new ArgumentException("附件列表无效。");
        var result = ids.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.String && v.TryGetGuid(out var id) && id != Guid.Empty
            ? id : throw new ArgumentException("附件标识无效。")).ToArray();
        if (result.Length > 20) throw new ArgumentException("每条消息最多附带 20 个文件。");
        if (result.Distinct().Count() != result.Length) throw new ArgumentException("不能重复绑定附件。");
        return result;
    }

    private static IQueryable<MeetingAttachment> ReadableFiles(MeetingSceneDbContext db, SceneContext context)
    {
        var messages = Visible(db, context);
        return db.Set<MeetingAttachment>().Where(a => a.MeetingId == context.Room &&
            a.MessageId != null && messages.Any(m => m.ID == a.MessageId));
    }

    private static MeetingAttachment[] Attached(MeetingSceneDbContext db, Guid message) =>
        db.Set<MeetingAttachment>().Where(a => a.MessageId == message).OrderBy(a => a.MessagePosition).ToArray();

    private static object Describe(MeetingAttachment a) =>
        new { attachmentId = a.ID, name = a.OriginalName, sizeBytes = a.SizeBytes, mediaType = a.MediaType, state = a.State };

    private static void BindAttachments(MeetingSceneDbContext db, SceneContext context, Guid message, Guid[] ids)
    {
        if (ids.Length == 0) return;
        var staged = db.Set<MeetingAttachment>().Where(a => a.MeetingId == context.Room &&
            a.UploaderParticipantId == context.Actor && a.State == "staged" && ids.Contains(a.ID)).ToDictionary(a => a.ID);
        if (staged.Count != ids.Length) throw new ArgumentException("附件不可用。");
        for (int i = 0; i < ids.Length; i++) staged[ids[i]].Bind(message,i);
    }

    public async Task<SceneBinaryResult> TransferAsync(SceneContext context, string operation, SceneBinaryRequest request,
        Func<Action,Task> commit, CancellationToken cancellationToken)
    {
        if (operation == "upload" && request.Method == "POST")
            return await Upload(context, request, commit, cancellationToken);
        if (operation != "download" || request.Method != "GET" ||
            !Guid.TryParse(request.Parameters.GetValueOrDefault("attachmentId"),out var id)) return new(404);
        using var db = database.Open();
        var file = await ReadableFiles(db,context).SingleOrDefaultAsync(a => a.ID == id,cancellationToken);
        if (file == null) return new(404);
        return new(200,files.Open(context.Room,file.StorageKey),file.MediaType,file.OriginalName);
    }

    private async Task<SceneBinaryResult> Upload(SceneContext context, SceneBinaryRequest request, Func<Action,Task> commit, CancellationToken ct)
    {
        var name = request.Parameters.GetValueOrDefault("name");
        if (string.IsNullOrWhiteSpace(name) || name.Length > 512 || name.Any(char.IsControl) ||
            !Guid.TryParse(request.Parameters.GetValueOrDefault("uploadRequestId"),out var id) || id == Guid.Empty) return new(400);
        name = Path.GetFileName(name.Replace('\\','/'));
        if (string.IsNullOrWhiteSpace(name)) return new(400);
        StagedAttachmentFile staged;
        try { staged = await files.WriteAsync(context.Room,request.Body,ct); }
        catch (AttachmentOperationException ex) { return Json(ex.Status,new { error = ex.Code, limitBytes = ex.LimitBytes }); }
        MeetingAttachment? item = null;
        bool retained = false;
        try
        {
            await commit(() =>
            {
                using var db = database.Open();
                using var tx = db.Database.BeginTransaction();
                item = db.Set<MeetingAttachment>().SingleOrDefault(a => a.MeetingId == context.Room &&
                    a.UploaderParticipantId == context.Actor && a.UploadRequestId == id);
                if (item != null) return;
                item = MeetingAttachment.Stage(context.Room,context.Actor,id,name,staged.SizeBytes,staged.MediaType,
                    staged.StorageKey,staged.ContentHash,DateTimeOffset.UtcNow);
                db.Add(item);
                db.SaveChanges();
                tx.Commit();
                retained = true;
            });
            if (item == null) throw new InvalidOperationException("宿主未完成提交。");
            if (item.OriginalName != name || item.ContentHash != staged.ContentHash || item.SizeBytes != staged.SizeBytes) return new(409);
            return Json(200,Describe(item));
        }
        finally { if (!retained) files.Delete(context.Room,staged.StorageKey); }
    }

    private static SceneBinaryResult Json(int status, object value) =>
        new(status,new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(value)), "application/json");
}
