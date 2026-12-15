using System.Text.Json;
using RoundTableMeeting.RoomChat.Domain.Entities;
using RoundTableMeeting.RoomChat.Repository.Sqlite.Database;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.RoomChat.Extension;

public sealed partial class MeetingScene
{
    private int MarkConversationRead(MeetingSceneDbContext db, SceneContext context, JsonElement input)
    {
        var id = ReadHistoryId(input, "messageId") ?? throw new ArgumentException("缺少已读消息。");
        if (context.Agents.ContainsKey(context.Actor)) throw new ArgumentException("仅限网页成员标记已读。");
        using var tx = db.Database.BeginTransaction();
        var visible = Visible(db, context);
        var last = visible.SingleOrDefault(m => m.ID == id) ?? throw new ArgumentException("找不到可见消息。");
        var messages = visible.Where(m => m.Sequence <= last.Sequence && m.Visibility == last.Visibility);
        if (last.Visibility == "private")
        {
            var peer = last.AuthorParticipantId == context.Actor ? last.RecipientParticipantId : last.AuthorParticipantId;
            messages = messages.Where(m => m.AuthorParticipantId == peer || m.RecipientParticipantId == peer);
        }

        var tasks = db.Set<MeetingDispatch>().Where(d => d.Room == context.Room && d.Recipient == context.Actor);
        var pending = tasks.Where(d => !d.TaskCompleted && d.MemberTaskId == d.MessageId &&
            messages.Any(m => m.ID == d.MessageId) &&
            !tasks.Any(done => done.TaskCompleted && done.MemberTaskId == d.MemberTaskId)).ToList();
        foreach (var task in pending)
            db.Add(new MeetingDispatch { Room = context.Room, Generation = context.Generation, Recipient = context.Actor,
                MessageId = task.MessageId, MemberTaskId = task.MemberTaskId, TaskCompleted = true });
        db.SaveChanges();
        tx.Commit();
        if (pending.Count > 0) OutboxChanged?.Invoke();
        return pending.Count;
    }

    private static object AgentHistory(MeetingSceneDbContext db, SceneContext context, JsonElement input, bool meeting)
    {
        int limit = 5;
        if (input.TryGetProperty("limit", out var size) &&
            (size.ValueKind != JsonValueKind.Number || !size.TryGetInt32(out limit) || limit is < 1 or > 10))
            throw new ArgumentException("每页可读取 1 到 10 条消息。");
        long? Position(string name)
        {
            if (!input.TryGetProperty(name, out var value)) return null;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var n) && n > 0) return n;
            throw new ArgumentException($"无效的历史消息位序 {name}。");
        }

        var before = Position("beforeSequence");
        var sequence = Position("sequence");
        var from = Position("fromSequence");
        var to = Position("toSequence");
        var messageId = ReadHistoryId(input, "messageId");
        if (from.HasValue != to.HasValue || from > to)
            throw new ArgumentException("请同时指定 fromSequence 和 toSequence，起点不能大于终点。");
        if ((messageId.HasValue && sequence.HasValue) ||
            ((messageId.HasValue || sequence.HasValue) && (before.HasValue || from.HasValue)))
            throw new ArgumentException("消息 ID、单条位序和分页范围不能混用。");

        var visible = Visible(db, context).AsNoTracking();
        var rows = visible.Select(message => new {
            Message = message, Sequence = visible.LongCount(previous => previous.Sequence <= message.Sequence)
        });
        // Rank against the full visible history, never against a filtered page or another member's positions.
        if (messageId.HasValue) rows = rows.Where(row => row.Message.ID == messageId.Value);
        if (sequence.HasValue) rows = rows.Where(row => row.Sequence == sequence.Value);
        if (from.HasValue && to.HasValue) rows = rows.Where(row => row.Sequence >= from.Value && row.Sequence <= to.Value);
        if (before.HasValue) rows = rows.Where(row => row.Sequence < before.Value);
        var page = rows.OrderByDescending(row => row.Message.Sequence).Take(limit + 1).ToList();
        bool hasMoreBefore = page.Count > limit;
        if (hasMoreBefore) page.RemoveAt(limit);
        page.Reverse();
        return new {
            guide = meeting ? "仅查阅历史不会显示工作。接手本人点名或私聊时，" + ActivityGuide : null,
            items = page.Select(row => Present(db, row.Message, row.Sequence)).ToArray(),
            hasMoreBefore, nextBeforeSequence = hasMoreBefore ? (long?)page[0].Sequence : null
        };
    }

    private static object HistoryPage(MeetingSceneDbContext db, SceneContext context, JsonElement input)
    {
        var visible = Visible(db, context).AsNoTracking();
        Guid? peer = ReadHistoryId(input, "peer");
        var scoped = peer.HasValue
            ? visible.Where(m => m.Visibility == "private" && (m.AuthorParticipantId == peer || m.RecipientParticipantId == peer))
            : visible.Where(m => m.Visibility == "public");
        if (peer == context.Actor) throw new ArgumentException("请选择私聊对端。");

        var limit = input.TryGetProperty("limit", out var size) && size.TryGetInt32(out var requested) ? requested : 100;
        if (limit is < 1 or > 100) throw new ArgumentException("分页大小必须介于 1 到 100 之间。");
        var before = ReadHistoryId(input, "before");
        var after = ReadHistoryId(input, "after");
        if (before.HasValue && after.HasValue) throw new ArgumentException("只能提供一个分页游标。");
        if ((before ?? after) is Guid cursor)
        {
            var anchor = scoped.Where(m => m.ID == cursor).Select(m => (long?)m.Sequence).SingleOrDefault();
            if (!anchor.HasValue) throw new ArgumentException("当前会话没有此分页游标。");
            scoped = before.HasValue ? scoped.Where(m => m.Sequence < anchor.Value) : scoped.Where(m => m.Sequence > anchor.Value);
        }

        var ordered = after.HasValue ? scoped.OrderBy(m => m.Sequence) : scoped.OrderByDescending(m => m.Sequence);
        var rows = ordered.Take(limit + 1).Select(m => new {
            Message = m,
            VisibleSequence = visible.LongCount(v => v.Sequence <= m.Sequence)
        }).ToList();
        bool hasMore = rows.Count > limit;
        if (hasMore) rows.RemoveAt(limit);
        if (!after.HasValue) rows.Reverse();
        return new { items = rows.Select(row => Present(db, row.Message, row.VisibleSequence)).ToArray(), hasMore };
    }

    // 附件面板与会话未读使用同一份轻量目录，正文由时间线分页读取。
    private static object HistoryIndex(MeetingSceneDbContext db, SceneContext context, JsonElement input)
    {
        var visible = Visible(db, context);
        var after = ReadHistoryId(input, "after");
        long offset = 0;
        if (after is Guid cursor)
        {
            var anchor = visible.Where(m => m.ID == cursor).Select(m => (long?)m.Sequence).SingleOrDefault()
                ?? throw new ArgumentException("找不到目录游标。");
            offset = visible.LongCount(m => m.Sequence <= anchor);
            visible = visible.Where(m => m.Sequence > anchor);
        }
        const int limit = 200;
        var rows = visible.OrderBy(m => m.Sequence).Take(limit + 1).Select(m => new {
            m.ID, m.AuthorParticipantId, m.AuthorKind, m.AuthorDisplayName, m.Visibility, m.RecipientParticipantId, m.CreatedAtUtc
        }).ToList();
        var hasMore = rows.Count > limit;
        if (hasMore) rows.RemoveAt(limit);
        var ids = rows.Select(m => m.ID).ToArray();
        var attachments = db.Set<MeetingAttachment>().Where(a => a.MessageId.HasValue && ids.Contains(a.MessageId.Value))
            .OrderBy(a => a.MessagePosition).AsEnumerable().ToLookup(a => a.MessageId!.Value);
        return new { hasMore, items = rows.Select((m,i) => new {
            id = m.ID, sequence = offset + i + 1, createdAt = m.CreatedAtUtc, authorParticipantId = m.AuthorParticipantId,
            authorKind = m.AuthorKind.ToString().ToLowerInvariant(), authorDisplayName = m.AuthorDisplayName,
            visibility = m.Visibility, recipient = m.RecipientParticipantId, attachments = attachments[m.ID].Select(Describe).ToArray()
        }).ToArray() };
    }

    private static Guid? ReadHistoryId(JsonElement input, string name)
    {
        if (!input.TryGetProperty(name, out var field) || field.ValueKind == JsonValueKind.Null) return null;
        if (field.ValueKind == JsonValueKind.String && field.TryGetGuid(out var id) && id != Guid.Empty) return id;
        throw new ArgumentException("无效的会话或消息标识。");
    }
}
