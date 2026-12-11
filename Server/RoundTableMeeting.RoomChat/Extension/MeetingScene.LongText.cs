using System.Security.Cryptography;
using RoundTableMeeting.RoomChat.Domain.Entities;
using System.Buffers;
using System.Text;
using System.Text.Json;
using RoundTableMeeting.RoomChat.Repository.Sqlite.Database;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.RoomChat.Extension;

public sealed partial class MeetingScene
{
    private sealed record TextManifest(int PartCount, long TotalBytes);
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static Guid PieceKey(Guid draft, string role) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"meeting-text/{draft:N}/{role}")).AsSpan(0, 16));

    private static MeetingAttachment? FindPiece(MeetingSceneDbContext db, SceneContext context, Guid key) =>
        db.Set<MeetingAttachment>().SingleOrDefault(a => a.MeetingId == context.Room &&
            a.UploaderParticipantId == context.Actor && a.UploadRequestId == key && a.MessageId == null);

    private object StageTextPart(MeetingSceneDbContext db, SceneContext context, JsonElement input)
    {
        if (!context.Agents.ContainsKey(context.Actor)) throw new ArgumentException("仅参会 Agent 可以暂存文本。");
        var draft = input.GetProperty("draftId").GetGuid();
        var index = input.GetProperty("index").GetInt32();
        var count = input.GetProperty("partCount").GetInt32();
        var total = input.GetProperty("totalBytes").GetInt64();
        var bytes = StrictUtf8.GetBytes(input.GetProperty("content").GetString() ?? "");
        if (draft == Guid.Empty || count is < 1 or > 8192 || index < 0 || index >= count ||
            total < count || total > maxFileBytes || total > count * 262144L ||
            bytes.Length is < 1 or > 262144 || bytes.Length > total)
            throw new ArgumentException("文本分片参数无效。");
        using var transaction = db.Database.BeginTransaction();
        var fingerprint = draft.ToString("D");
        if (db.MeetingMessages.Any(m => m.MeetingId == context.Room && m.AuthorParticipantId == context.Actor &&
            m.PayloadFingerprint == fingerprint)) throw new ArgumentException("此草稿已经发表。");
        var created = new List<string>();
        void Save(Guid key, string name, byte[] value)
        {
            var previous = FindPiece(db, context, key);
            if (previous != null)
            {
                if (previous.ContentHash != Convert.ToHexString(SHA256.HashData(value))) throw new ArgumentException("同一分片标识的内容不一致。");
                return;
            }
            using var stream = new MemoryStream(value, false);
            var staged = files.WriteAsync(context.Room, stream, CancellationToken.None).GetAwaiter().GetResult();
            created.Add(staged.StorageKey);
            db.Add(MeetingAttachment.Stage(context.Room, context.Actor, key, name, staged.SizeBytes,
                staged.MediaType, staged.StorageKey, staged.ContentHash, DateTimeOffset.UtcNow));
        }
        try
        {
            Save(PieceKey(draft, "manifest"), "draft.json", JsonSerializer.SerializeToUtf8Bytes(new TextManifest(count, total)));
            Save(PieceKey(draft, $"part/{index}"), "part.txt", bytes);
            db.SaveChanges();
            transaction.Commit();
            created.Clear();
        }
        finally { foreach (var key in created) files.Delete(context.Room, key); }
        return new { draftId = draft, index, partCount = count };
    }

    private Stream AssembleText(MeetingSceneDbContext db, SceneContext context, Guid draft, List<MeetingAttachment> pieces)
    {
        Stream Open(string role)
        {
            var piece = FindPiece(db, context, PieceKey(draft, role)) ?? throw new ArgumentException("草稿缺少文本分片。");
            pieces.Add(piece);
            return files.Open(context.Room, piece.StorageKey);
        }
        using var header = Open("manifest");
        var descriptor = JsonSerializer.Deserialize<TextManifest>(header) ?? throw new ArgumentException("草稿清单无效。");
        var buffer = new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose);
        try
        {
            for (var i = 0; i < descriptor.PartCount; i++)
            {
                using var part = Open($"part/{i}");
                if (buffer.Length + part.Length > descriptor.TotalBytes) throw new ArgumentException("分片总字节数不符。");
                part.CopyTo(buffer);
            }
            if (buffer.Length != descriptor.TotalBytes) throw new ArgumentException("分片总字节数不符。");
            buffer.Position = 0;
            return buffer;
        }
        catch { buffer.Dispose(); throw; }
    }

    private object ReadMessageText(MeetingSceneDbContext db, SceneContext context, JsonElement input)
    {
        var messageId = input.GetProperty("messageId").GetGuid();
        var offset = input.TryGetProperty("offsetBytes", out var start) ? start.GetInt64() : 0L;
        var limit = input.TryGetProperty("limitBytes", out var length) ? length.GetInt32() : 4096;
        if (offset < 0 || limit is < 4 or > 65536) throw new ArgumentException("全文读取范围无效。");
        var original = Visible(db, context).Where(m => m.ID == messageId).Select(m => m.OriginalTextAttachmentId).SingleOrDefault();
        if (original == null) throw new ArgumentException("找不到可见的消息全文。");
        var file = ReadableFiles(db, context).Single(a => a.ID == original && a.MessageId == messageId);
        if (offset > file.SizeBytes) throw new ArgumentException("读取位置超过全文长度。");

        using var stream = files.Open(context.Room, file.StorageKey);
        stream.Seek(offset, SeekOrigin.Begin);
        var bytes = new byte[(int)Math.Min(limit, file.SizeBytes - offset)];
        stream.ReadExactly(bytes);
        var consumed = 0;
        while (consumed < bytes.Length)
        {
            var status = Rune.DecodeFromUtf8(bytes.AsSpan(consumed), out _, out var count);
            if (status == OperationStatus.NeedMoreData) break;
            if (status != OperationStatus.Done) throw new ArgumentException("读取位置不是有效的 UTF-8 字符边界。");
            consumed += count;
        }
        return new { content = Encoding.UTF8.GetString(bytes, 0, consumed),
            nextOffsetBytes = offset + consumed < file.SizeBytes ? (long?)(offset + consumed) : null, totalBytes = file.SizeBytes };
    }
}
