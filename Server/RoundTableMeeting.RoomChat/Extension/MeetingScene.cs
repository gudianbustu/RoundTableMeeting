using System.Text;
using System.Text.Json;
using RoundTableMeeting.RoomChat.Application.RealtimeChat;
using RoundTableMeeting.RoomChat.Domain.Entities;
using RoundTableMeeting.RoomChat.Domain.Enums;
using RoundTableMeeting.RoomChat.Repository.Sqlite.Database;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.RoomChat.Extension;

public sealed partial class MeetingScene : ISceneExtension, ISceneWebEventSource, ISceneBinaryExtension
{
    /// <inheritdoc/>
    public event Action? OutboxChanged;

    private MeetingDatabase database = null!;
    private readonly HashSet<Guid> quarantined = [];

    /// <summary>仅在启动扫描前或投递已排空时调用。未完成补偿的作业保留到下次恢复。</summary>
    public void QuarantinePolicies(PolicyJob[] jobs)
    {
        foreach (var job in jobs)
        {
            quarantined.Add(job.Id);
            quarantined.UnionWith(job.Pending);
        }
    }
    public IReadOnlyList<SceneTool> Tools { get; } = [new("reply", "回复发给自己的会议点名待办。",
        JsonSerializer.SerializeToElement(new { type = "object", properties = new {
            taskId = new { type = "string", format = "uuid" }, content = new { type = "string" }, attachmentIds = new { type = "array", items = new { type = "string", format = "uuid" }, uniqueItems = true }
        }, required = new[] { "taskId", "content" }, additionalProperties = false })),
        SendTool(false), SendTool(true), RespondTool, ChangesTool,
        new("upload_attachment", "取得上传票据。使用票据 POST 原始文件，响应中的 attachmentId 可随 reply 提交。默认会议上传工作附件可提供 report_activity 返回的 activityId 以展示传输。",
            JsonSerializer.SerializeToElement(new { type = "object", properties = new { name = new { type = "string" }, uploadRequestId = new { type = "string", format = "uuid" },
                activityId = new { type = "string", format = "uuid" } },
                required = new[] { "name", "uploadRequestId" }, additionalProperties = false })),
        new("download_attachment", "取得当前成员可见附件的下载票据。",
            JsonSerializer.SerializeToElement(new { type = "object", properties = new { attachmentId = new { type = "string", format = "uuid" } },
                required = new[] { "attachmentId" }, additionalProperties = false })),
        new("stage_text_part", "私下暂存 UTF-8 文本分片，index 从 0 开始。重试时保留草稿标识和分片内容。",
            JsonSerializer.SerializeToElement(new { type = "object", properties = new { draftId = new { type = "string", format = "uuid" },
                index = new { type = "integer" }, partCount = new { type = "integer" }, totalBytes = new { type = "integer" }, content = new { type = "string" } },
                required = new[] { "draftId", "index", "partCount", "totalBytes", "content" }, additionalProperties = false })),
        new("submit_staged_text", "合并全部分片并发表。reply 提供 taskId，private 提供 recipient。",
            JsonSerializer.SerializeToElement(new { type = "object", properties = new { draftId = new { type = "string", format = "uuid" },
                destination = new { type = "string", @enum = new[] { "public", "private", "reply" } },
                recipient = new { type = "string", format = "uuid" }, taskId = new { type = "string", format = "uuid" },
                attachmentIds = new { type = "array", items = new { type = "string", format = "uuid" } } },
                required = new[] { "draftId", "destination" }, additionalProperties = false })),
        new("read_message_text", "按 UTF-8 字节范围读取可见会议消息的全文附件，使用 nextOffsetBytes 读取下一页。",
            JsonSerializer.SerializeToElement(new { type = "object", properties = new {
                messageId = new { type = "string", format = "uuid" }, offsetBytes = new { type = "integer", minimum = 0 },
                limitBytes = new { type = "integer", minimum = 4, maximum = 65536 } },
                required = new[] { "messageId" }, additionalProperties = false })),
        new("history", "按 messageId、个人可见位序 sequence 或闭区间 fromSequence 和 toSequence 查询，三者选一。默认最近 5 条，每页最多 10 条。续页保留范围并将 nextBeforeSequence 传入 beforeSequence。",
            JsonSerializer.SerializeToElement(new { type = "object", properties = new {
                messageId = new { type = "string", format = "uuid" }, sequence = new { type = "integer", minimum = 1 },
                fromSequence = new { type = "integer", minimum = 1 }, toSequence = new { type = "integer", minimum = 1 },
                beforeSequence = new { type = "integer", minimum = 1 }, limit = new { type = "integer", minimum = 1, maximum = 10 }
            }, additionalProperties = false })),
        new("skip", "跳过发给自己的可选接话待办。", JsonSerializer.SerializeToElement(new {
            type = "object", properties = new { taskId = new { type = "string", format = "uuid" } },
            required = new[] { "taskId" }, additionalProperties = false }))];

    private static SceneTool SendTool(bool privateMessage)
    {
        var properties = new Dictionary<string, object>
        {
            ["clientSubmissionId"] = new { type = "string", format = "uuid" },
            ["replyToMessageId"] = new { type = "string", format = "uuid" },
            ["content"] = new { type = "string" },
            ["attachmentIds"] = new { type = "array", items = new { type = "string", format = "uuid" }, uniqueItems = true }
        };
        properties["candidates"] = new { type = "array", description = "个人点名：选择成员 ID，并给出 @显示名 在正文中的 UTF-16 起始位置和长度。",
            items = new { type = "object", properties = new { participantId = new { type = "string", format = "uuid" },
                startOffset = new { type = "integer", minimum = 0 }, length = new { type = "integer", minimum = 2 } },
                required = new[] { "participantId", "startOffset", "length" }, additionalProperties = false } };
        if (privateMessage)
        {
            properties["recipientParticipantId"] = new { type = "string", format = "uuid" };
            properties["recipientDisplayName"] = new { type = "string" };
        }
        return new SceneTool(privateMessage ? "send_private_message" : "send_public_message",
            privateMessage ? "向一名在会成员发送私聊。用成员 ID 或会议昵称指定收件人，重试沿用原提交标识。" : "主动向公开讨论发言，重试沿用原提交标识。",
            JsonSerializer.SerializeToElement(new { type = "object", properties, required = new[] { "clientSubmissionId", "content" }, additionalProperties = false }));
    }

    private long maxFileBytes;

    public void Initialize(string root)
    {
        database = new MeetingDatabase(root);
        database.Initialize();
        maxFileBytes = ReadLimit(root);
        files = new(root, maxFileBytes);
    }

    public object Invoke(SceneContext context, string action, JsonElement input) =>
        Invoke(context, action, input, null, null);

    public object Invoke(SceneContext context, string action, JsonElement input,
        ISceneChatSendRule? sendRule, ISceneChatDeliveryRule? deliveryRule, string? policyId = null)
    {
        if (action == "attachmentLimits") return new { maxFileBytes };
        using var db = database.Open();
        if (action == "upload_attachment")
        {
            var name = input.GetProperty("name").GetString();
            if (string.IsNullOrWhiteSpace(name) || name.Length > 512 || name.Any(char.IsControl) ||
                !input.GetProperty("uploadRequestId").TryGetGuid(out var requestId) || requestId == Guid.Empty)
                throw new ArgumentException("请提供文件名和稳定的上传请求标识。");
            return new SceneTransferIntent("POST","upload",new Dictionary<string,string> { ["name"] = name, ["uploadRequestId"] = requestId.ToString("D") });
        }
        if (action == "download_attachment")
        {
            if (!input.GetProperty("attachmentId").TryGetGuid(out var attachmentId) ||
                !ReadableFiles(db, context).Any(a => a.ID == attachmentId)) throw new ArgumentException("附件不可见。");
            return new SceneTransferIntent("GET","download",new Dictionary<string,string> { ["attachmentId"] = attachmentId.ToString("D") });
        }
        if (action == "stage_text_part") return StageTextPart(db, context, input);
        if (action == "read_message_text") return ReadMessageText(db, context, input);
        if (action == "submissionResult")
        {
            var submissionId = input.GetProperty("submissionId").GetGuid();
            var visible = Visible(db, context);
            var saved = visible.SingleOrDefault(m => m.AuthorParticipantId == context.Actor && m.ClientSubmissionId == submissionId);
            return new { message = saved == null ? null : Present(db, saved, visible.LongCount(m => m.Sequence <= saved.Sequence)) };
        }
        if (action == "respond") return Respond(db, context, input, sendRule);
        if (action == "response_changes") return ResponseChanges(db, context, input);
        if (action == "historyIndex") return HistoryIndex(db, context, input);
        if (action == "historyMessage")
        {
            var idToRead = ReadHistoryId(input, "id");
            var visible = Visible(db, context);
            var row = visible.SingleOrDefault(m => m.ID == idToRead) ?? throw new ArgumentException("找不到可见消息。");
            return Present(db,row,visible.LongCount(m => m.Sequence <= row.Sequence));
        }
        if (action == "historyPage") return HistoryPage(db, context, input);
        if (action == "markConversationRead") return MarkConversationRead(db, context, input);
        if (action == "history") return AgentHistory(db, context, input, policyId == "meeting");

        if (action is "discussion" or "setDiscussion") return Discussion(db, context, action, input,
            deliveryRule as ISceneMeetingDiscussion ?? throw new ArgumentException("当前场景未启用讨论模式。"));
        if (action == "skip")
        {
            var taskId = input.GetProperty("taskId").GetGuid();
            if (!context.Agents.TryGetValue(context.Actor, out var epoch) ||
                db.Set<MeetingDispatch>().Where(e => e.Id == taskId && e.Room == context.Room &&
                    e.Generation == context.Generation && e.Recipient == context.Actor && e.Epoch == epoch &&
                    e.Optional && (policyId != "meeting" || !e.NotificationOnly) && e.ReplyId == null).ExecuteUpdate(set => set.SetProperty(e => e.Skipped, true)
                        .SetProperty(e => e.HandedOff, e => policyId != "meeting" && e.HandedOff)) != 1)
                throw new ArgumentException("此待办不能跳过。");
            OutboxChanged?.Invoke();
            return new { skipped = true };
        }
        bool agentSend = action is "send_public_message" or "send_private_message";
        if (!agentSend && action is not ("reply" or "send" or "submit_staged_text")) throw new ArgumentException("未知会议操作。");
        var stagedText = action == "submit_staged_text";
        Guid? draft = stagedText ? input.GetProperty("draftId").GetGuid() : null;
        var destination = stagedText ? input.GetProperty("destination").GetString() : null;
        if (stagedText && (draft == Guid.Empty || destination is not ("public" or "private" or "reply") ||
            (destination == "private") != input.TryGetProperty("recipient", out _) ||
            (destination == "reply") != input.TryGetProperty("taskId", out _))) throw new ArgumentException("分片消息的发送目标无效。");
        var isReply = action == "reply" || destination == "reply";
        var members = context.GetMembers().Where(m => m.MembershipState == SceneMembershipState.Joined).ToArray();
        var author = members.Single(m => m.ParticipantId == context.Actor);
        if ((agentSend || stagedText || isReply) != (author.Type == SceneMemberType.Agent)) throw new ArgumentException("当前成员不能执行此操作。");
        var content = stagedText ? "" : input.GetProperty("content").GetString() ?? "";
        var attachments = AttachmentIds(input);
        if (!stagedText && attachments.Length == 0 && string.IsNullOrWhiteSpace(content)) throw new ArgumentException("请输入回复或发言正文。");
        var id = isReply ? input.GetProperty("taskId").GetGuid() : draft ?? input.GetProperty(agentSend ? "clientSubmissionId" : "submissionId").GetGuid();
        if (id == Guid.Empty) throw new ArgumentException("提交标识不能为空。");

        using var transaction = db.Database.BeginTransaction();
        var dispatches = db.Set<MeetingDispatch>();
        Guid? peer = null;
        if (action == "send_private_message")
        {
            Guid? byId = ReadHistoryId(input, "recipientParticipantId");
            if (input.TryGetProperty("recipientDisplayName", out var name))
            {
                var normalized = name.GetString()?.Trim().Normalize();
                var matches = members.Where(m => string.Equals(m.DisplayName.Normalize(), normalized, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (matches.Length != 1 || byId.HasValue && matches[0].ParticipantId != byId)
                    throw new ArgumentException("收件人昵称不唯一或与成员标识不匹配。");
                byId = matches[0].ParticipantId;
            }
            if (!byId.HasValue || byId == context.Actor || !members.Any(m => m.ParticipantId == byId))
                throw new ArgumentException("请选择其他在会成员进行私聊。");
            peer = byId;
        }
        else if (!agentSend && !isReply && input.TryGetProperty("recipient", out var target) && target.ValueKind != JsonValueKind.Null)
        {
            peer = target.GetGuid();
            if (peer == context.Actor || !members.Any(m => m.ParticipantId == peer))
                throw new ArgumentException("请选择其他在会成员进行私聊。");
        }
        MeetingDispatch? task = null;
        MeetingMessage? prior;
        if (isReply)
        {
            task = dispatches.SingleOrDefault(e => e.Id == id && e.MemberTaskId == null && !e.DesktopNotification && e.Room == context.Room &&
                e.Generation == context.Generation && e.Recipient == context.Actor);
            if (task == null || policyId == "meeting" && task.NotificationOnly || task.Skipped || !context.Agents.TryGetValue(context.Actor, out var epoch) || epoch != task.Epoch)
                throw new ArgumentException("当前成员没有此点名待办。");
            var original = db.MeetingMessages.Single(m => m.ID == task.MessageId && m.MeetingId == context.Room);
            if (original.Visibility == "private")
            {
                peer = original.AuthorParticipantId;
                if (original.RecipientParticipantId != context.Actor || !members.Any(m => m.ParticipantId == peer))
                    throw new ArgumentException("私聊对端已离场。");
            }
            prior = task.ReplyId is Guid reply ? db.MeetingMessages.Single(m => m.ID == reply) : null;
        }
        else
        {
            prior = db.MeetingMessages.SingleOrDefault(m => m.MeetingId == context.Room &&
                m.AuthorParticipantId == context.Actor && m.ClientSubmissionId == id);
        }
        Guid? replyTo = task?.MessageId;
        if (!isReply && input.TryGetProperty("replyToMessageId", out var reference) && reference.ValueKind != JsonValueKind.Null)
        {
            if (!reference.TryGetGuid(out var referenceId)) throw new ArgumentException("引用消息标识无效。");
            var original = Visible(db, context).SingleOrDefault(m => m.ID == referenceId);
            if (original == null) throw new ArgumentException("找不到可见的引用消息。");
            Guid? originalPeer = original.Visibility == "private"
                ? original.AuthorParticipantId == context.Actor ? original.RecipientParticipantId : original.AuthorParticipantId
                : null;
            if (peer != originalPeer) throw new ArgumentException("仅能引用当前会话中的消息。");
            replyTo = referenceId;
        }
        var pieces = new List<MeetingAttachment>();
        var candidates = input.TryGetProperty("candidates", out var selected)
            ? selected.Deserialize<RoundTableMeeting.RoomChat.Abstraction.Contracts.RealtimeChat.MentionCandidateDto[]>(JsonSerializerOptions.Web) : null;
        var fingerprint = draft?.ToString("D") ?? "";
        if (!draft.HasValue && candidates is {Length: > 0})
            fingerprint = JsonSerializer.Serialize(candidates.OrderBy(c => c.StartOffset).ThenBy(c => c.ParticipantId));
        if (draft.HasValue && db.MeetingMessages.Any(m => m.MeetingId == context.Room && m.AuthorParticipantId == context.Actor &&
            m.PayloadFingerprint == fingerprint && m.ClientSubmissionId != id)) throw new ArgumentException("此草稿已用于其他提交。");
        if (prior != null && prior.PayloadFingerprint != fingerprint) throw new ArgumentException("提交标识已用于其他正文。");
        using var assembled = draft.HasValue && prior == null ? AssembleText(db, context, draft.Value, pieces) : null;
        if (assembled != null)
        {
            var length = assembled.Length > 1_000_000 ? 192 : (int)assembled.Length;
            var preview = new byte[length];
            assembled.ReadExactly(preview);
            if (assembled.Position < assembled.Length)
            {
                var next = assembled.ReadByte();
                while ((next & 0xc0) == 0x80) next = preview[--length];
            }
            content = StrictUtf8.GetString(preview, 0, length);
            assembled.Position = 0;
            if (string.IsNullOrWhiteSpace(content) && assembled.Length <= 1_000_000 && attachments.Length == 0)
                throw new ArgumentException("请输入回复或发言正文。");
        }
        else if (stagedText && prior != null) content = prior.Content;
        byte[]? originalBytes = null;
        if ((isReply || agentSend) && Encoding.UTF8.GetByteCount(content) > 1_000_000)
        {
            originalBytes = Encoding.UTF8.GetBytes(content);
            if (originalBytes.LongLength > maxFileBytes) throw new ArgumentException("消息全文超过附件大小限制。");
            var end = 192;
            while ((originalBytes[end] & 0xc0) == 0x80) end--;
            content = Encoding.UTF8.GetString(originalBytes, 0, end);
        }
        if (prior != null)
        {
            var linked = Attached(db, prior.ID);
            var previousOriginal = linked.SingleOrDefault(a => a.ID == prior.OriginalTextAttachmentId);
            if (!stagedText && (previousOriginal != null) != (originalBytes != null) ||
                originalBytes != null && previousOriginal!.ContentHash != Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(originalBytes)))
                throw new ArgumentException("该标识已用于其他正文。");
            if (prior.ReplyToMessageId != replyTo || prior.Content != content || prior.RecipientParticipantId != peer || !linked.Where(a => a.ID != prior.OriginalTextAttachmentId).Select(a => a.ID).SequenceEqual(attachments)) throw new ArgumentException("该标识已用于其他正文。");
            return Present(db,prior, Visible(db, context).LongCount(m => m.Sequence <= prior.Sequence));
        }

        sendRule?.ValidateChatSend(context, peer);
        var sequence = db.MeetingMessages.Where(m => m.MeetingId == context.Room).Max(m => (long?)m.Sequence) ?? 0;
        var message = MeetingMessage.CreateParticipant(context.Room, sequence + 1, context.Actor,
            author.Type == SceneMemberType.Agent ? MessageAuthorKind.Agent : MessageAuthorKind.Human, author.DisplayName, content, id, DateTimeOffset.UtcNow);
        message.SetScope(peer.HasValue ? "private" : "public", peer, replyTo, fingerprint);
        BindAttachments(db, context, message.ID, attachments);
        db.MeetingMessages.Add(message);
        if (task == null && policyId == "meeting" && replyTo.HasValue && context.Agents.TryGetValue(context.Actor, out var actorEpoch))
            task = dispatches.SingleOrDefault(d => d.Room == context.Room && d.Generation == context.Generation &&
                d.MessageId == replyTo && d.Recipient == context.Actor && d.Epoch == actorEpoch &&
                d.MemberTaskId == null && !d.DesktopNotification && !d.NotificationOnly && !d.Skipped && d.ReplyId == null);
        if (task != null)
        {
            task.ReplyId = message.ID;
            if (policyId == "meeting") task.HandedOff = false;
        }
        dispatches.Add(new MeetingDispatch { Room = context.Room, Generation = context.Generation, MessageId = message.ID });
        var mentions = new MessageMentionParser().Parse(message.Content,
            members.Select(m => new MentionParticipant(m.ParticipantId, m.DisplayName, m.DisplayName.Normalize(NormalizationForm.FormC).ToUpperInvariant())).ToArray(), candidates);
        bool hasGroup = false;
        if (!peer.HasValue && deliveryRule is ISceneMeetingDiscussion) mentions = PublicGroupMentions.Expand(message.Content, mentions, members, out hasGroup);
        var routing = new ChatRoutingMessage(peer, mentions.Select(m => m.ParticipantId).Distinct().ToArray(),
            deliveryRule is ISceneMeetingDiscussion && FreeDiscussion(db, context.Room), hasGroup)
        {
            MessageId = message.ID,
            Content = content,
            ReplyToMessageId = replyTo
        };
        foreach (var mention in mentions)
        {
            if (peer.HasValue && mention.ParticipantId != peer) continue;
            db.MessageMentions.Add(MessageMention.Create(context.Room, message.ID, mention.ParticipantId,
                mention.DisplayName, mention.StartOffset, mention.Length, mention.IsGroup));
        }
        foreach (var recipient in routing.Mentions.Where(id => id != context.Actor && (!peer.HasValue || peer == id)))
        {
            if (members.Any(m => m.ParticipantId == recipient && m.Type == SceneMemberType.Human))
                dispatches.Add(new MeetingDispatch { Room = context.Room, Generation = context.Generation,
                    MessageId = message.ID, Recipient = recipient, DesktopNotification = true });
        }
        if (deliveryRule != null && policyId != null)
        {
            var snapshot = new RoutingSnapshot(policyId, context.Actor, context.IsCreator, context.Agents,
                members.ToArray(), routing, PolicyOrigin(policyId));
            dispatches.Add(new MeetingDispatch { Room = context.Room, Generation = context.Generation,
                MessageId = message.ID, RoutingJson = JsonSerializer.Serialize(snapshot) });
        }
        else AddAgentDeliveries(dispatches, context, routing, deliveryRule, message.ID, author.DisplayName, content, null);
        foreach (var reminder in dispatches.Local.Where(d => d.MessageId == message.ID && d.DesktopNotification).ToArray())
            dispatches.Add(new MeetingDispatch { Room = context.Room, Generation = context.Generation,
                MessageId = message.ID, Recipient = reminder.Recipient, MemberTaskId = message.ID });
        if (replyTo.HasValue && dispatches.Any(d => d.Room == context.Room &&
            d.Recipient == context.Actor && d.MemberTaskId == replyTo && !d.TaskCompleted))
            dispatches.Add(new MeetingDispatch { Room = context.Room, Generation = context.Generation, MessageId = message.ID,
                Recipient = context.Actor, MemberTaskId = replyTo, TaskCompleted = true });
        string? uncommittedFile = null;
        try
        {
            if (originalBytes != null || assembled?.Length > 1_000_000)
            {
                using var stream = originalBytes == null ? null : new MemoryStream(originalBytes, writable:false);
                var staged = files.WriteAsync(context.Room, assembled ?? stream!, CancellationToken.None).GetAwaiter().GetResult();
                uncommittedFile = staged.StorageKey;
                var original = MeetingAttachment.Stage(context.Room, context.Actor, Guid.NewGuid(), "消息全文.txt",
                    staged.SizeBytes, "text/plain; charset=utf-8", staged.StorageKey, staged.ContentHash, DateTimeOffset.UtcNow);
                original.Bind(message.ID, attachments.Length);
                db.Add(original);
                message.SetOriginalText(original.ID);
                attachments = [.. attachments, original.ID];
            }
            if (attachments.Length > 0)
            {
                var manifest = JsonSerializer.Serialize(attachments.Select(attachmentId =>
                    Describe(db.Set<MeetingAttachment>().Local.Single(a => a.ID == attachmentId))));
                foreach (var delivery in dispatches.Local.Where(d => d.MessageId == message.ID && d.Recipient != null && !d.DesktopNotification && d.MemberTaskId == null))
                    delivery.Guide += $"\n消息附件（用 chat_download_attachment 获取）：{manifest}";
            }
            db.RemoveRange(pieces);
            db.SaveChanges();
            transaction.Commit();
            uncommittedFile = null;
            OutboxChanged?.Invoke();
            foreach (var piece in pieces) files.Delete(context.Room, piece.StorageKey);
        }
        finally
        {
            if (uncommittedFile != null) files.Delete(context.Room, uncommittedFile);
        }
        return Present(db,message, Visible(db, context).LongCount(m => m.Sequence <= message.Sequence));
    }

    private sealed record RoutingSnapshot(string PolicyId, Guid Actor, bool IsCreator,
        IReadOnlyDictionary<Guid, long> Agents, SceneMember[] Members, ChatRoutingMessage Message,
        string? Origin = null, Guid[]? Derived = null, Guid? RetiredBy = null);

    public void RoutePending(Func<string, ISceneChatDeliveryRule?> resolve, Action<Exception> report)
    {
        using var scan = database.Open();
        var jobs = scan.Set<MeetingDispatch>().Where(d => d.RoutingJson != null && !d.HandedOff).Select(d => d.Id).ToList();
        foreach (var id in jobs)
        {
            try
            {
                using var db = database.Open();
                using var tx = db.Database.BeginTransaction();
                var dispatches = db.Set<MeetingDispatch>();
                var job = dispatches.SingleOrDefault(d => d.Id == id);
                if (job?.RoutingJson == null || job.HandedOff || quarantined.Contains(id)) continue;
                var saved = JsonSerializer.Deserialize<RoutingSnapshot>(job.RoutingJson)!;
                if (saved.Origin != PolicyOrigin(saved.PolicyId))
                    throw new InvalidDataException("聊天路由来源不明或已变化，已隔离。");
                var rule = resolve(saved.PolicyId);
                if (rule == null) continue;
                var ctx = new SceneContext(job.Room, job.Generation, saved.Actor, () => saved.Agents, saved.IsCreator)
                    { GetMembers = () => saved.Members };
                var msg = db.MeetingMessages.Single(m => m.ID == job.MessageId);
                var files = Attached(db, msg.ID);
                AddAgentDeliveries(dispatches, ctx, saved.Message, rule, msg.ID, msg.AuthorDisplayName,
                    msg.Content, files.Length == 0 ? null : JsonSerializer.Serialize(files.Select(Describe)));
                if (saved.Origin == null) db.Remove(job);
                else
                {
                    job.HandedOff = true;
                    job.RoutingJson = JsonSerializer.Serialize(saved with
                    {
                        Derived = dispatches.Local.Where(d => d.Id != job.Id).Select(d => d.Id).ToArray()
                    });
                }
                db.SaveChanges();
                tx.Commit();
            }
            catch (Exception ex) { report(ex); }
        }
    }

    private static void AddAgentDeliveries(DbSet<MeetingDispatch> dispatches, SceneContext context,
        ChatRoutingMessage routing, ISceneChatDeliveryRule? deliveryRule, Guid messageId,
        string authorName, string content, string? manifest)
    {
        var peer = routing.PrivateRecipient;
        var targets = deliveryRule != null ? deliveryRule.RouteChat(context, routing) :
            (peer is Guid to ? new[] { to } : routing.Mentions)
                .Select(id => new ChatDeliveryTarget(id, SceneDeliveryPurpose.Notification)).ToArray();
        foreach (var target in targets.DistinctBy(t => t.Recipient))
        {
            if (target.Recipient == context.Actor || peer.HasValue && peer != target.Recipient ||
                !context.Agents.TryGetValue(target.Recipient, out var epoch)) continue;
            var delivery = new MeetingDispatch { Room = context.Room, Generation = context.Generation,
                MessageId = messageId, Recipient = target.Recipient, Epoch = epoch, Optional = target.Optional,
                NotificationOnly = target.Purpose == SceneDeliveryPurpose.Notification };
            var label = peer.HasValue ? "私聊消息" : target.Optional ? "自由讨论" : "公屏点名";
            delivery.Guide = $"{label}：{authorName}：{content}";
            if (!string.IsNullOrWhiteSpace(target.Guide))
                delivery.Guide += "\n" + target.Guide;
            else if (!delivery.NotificationOnly && deliveryRule is ISceneMeetingDiscussion discussion)
                delivery.Guide += "\n" + discussion.ReplyGuide(delivery.Id, target.Optional);
            if (manifest != null) delivery.Guide += $"\n消息附件：{manifest}";
            dispatches.Add(delivery);
            if (!delivery.NotificationOnly && !delivery.Optional)
                dispatches.Add(new MeetingDispatch { Room = context.Room, Generation = context.Generation,
                    MessageId = messageId, Recipient = target.Recipient, MemberTaskId = messageId });
        }
    }

    private static bool FreeDiscussion(MeetingSceneDbContext db, Guid room) =>
        db.Set<MeetingDiscussionChange>().Where(c => c.MeetingId == room).OrderByDescending(c => c.Sequence)
            .Select(c => c.FreeDiscussion).FirstOrDefault();

    private object Discussion(MeetingSceneDbContext db, SceneContext context, string action, JsonElement input, ISceneMeetingDiscussion policy)
    {
        if (action == "discussion") return new { mode = FreeDiscussion(db, context.Room) ? "free" : "directed" };
        var (free, description) = policy.ChangeMode(context, input.GetProperty("mode").GetString());
        var mode = free ? "free" : "directed";
        using var tx = db.Database.BeginTransaction();
        if (free != FreeDiscussion(db, context.Room))
        {
            var sequence = (db.MeetingMessages.Where(m => m.MeetingId == context.Room).Max(m => (long?)m.Sequence) ?? 0) + 1;
            var notice = MeetingMessage.CreateSystem(context.Room, sequence, "会议", description,
                Guid.NewGuid(), DateTimeOffset.UtcNow);
            db.MeetingMessages.Add(notice);
            db.Set<MeetingDiscussionChange>().Add(MeetingDiscussionChange.Create(context.Room, sequence, free));
            db.Add(new MeetingDispatch { Room = context.Room, Generation = context.Generation, MessageId = notice.ID });
            db.Add(new MeetingDispatch { Room = context.Room, Generation = context.Generation, MessageId = notice.ID, DiscussionMode = mode });
            db.SaveChanges();
        }
        tx.Commit();
        OutboxChanged?.Invoke();
        return new { mode };
    }

    /// <summary>为场景提供当前房间的单条公屏消息，不返回附件或私聊。</summary>
    public ScenePublicMessage? ReadPublicMessage(Guid room, Guid messageId)
    {
        using var db = database.Open();
        return db.MeetingMessages.AsNoTracking()
            .Where(m => m.MeetingId == room && m.ID == messageId && m.Visibility == "public")
            .Select(m => new ScenePublicMessage(m.AuthorDisplayName, m.Content)).SingleOrDefault();
    }

    private static IQueryable<MeetingMessage> Visible(MeetingSceneDbContext db, SceneContext context) =>
        db.MeetingMessages.Where(m => m.MeetingId == context.Room && (m.Visibility == "public" ||
            m.AuthorParticipantId == context.Actor || m.RecipientParticipantId == context.Actor));

    private static object Present(MeetingSceneDbContext db, MeetingMessage m, long sequence) => new {
        mentions = db.MessageMentions.AsNoTracking().Where(row => row.MessageId == m.ID).OrderBy(row => row.StartOffset)
            .Select(row => new { participantId = row.TargetParticipantId, displayName = row.TargetDisplayName, row.StartOffset, row.Length, row.IsGroup }).ToArray(),
        responses = Responses(db, m.ID),
        attachments = Attached(db,m.ID).Select(Describe).ToArray(), id = m.ID, sequence, visibility = m.Visibility, recipient = m.RecipientParticipantId, content = m.Content, originalTextAttachmentId = m.OriginalTextAttachmentId,
        createdAt = m.CreatedAtUtc, authorKind = m.AuthorKind.ToString().ToLowerInvariant(), authorDisplayName = m.AuthorDisplayName, authorParticipantId = m.AuthorParticipantId, replyToMessageId = m.ReplyToMessageId };

    public IReadOnlyList<SceneDelivery> Pending()
    {
        using var db = database.Open();
        var tasks = (from e in db.Set<MeetingDispatch>() join m in db.MeetingMessages on e.MessageId equals m.ID
                where !e.HandedOff && e.MemberTaskId == null && !e.DesktopNotification && e.Recipient != null select new { e, m }).AsEnumerable()
            .Where(x => !quarantined.Contains(x.e.Id))
            .Select(x => new SceneDelivery(x.e.Id, x.e.Room, x.e.Generation, x.e.Recipient!.Value, x.e.Epoch,
                x.e.NotificationOnly ? SceneDeliveryPurpose.Notification : SceneDeliveryPurpose.ActionRequired, x.e.Guide) {
                    ActivityRecipients = x.m.Visibility == "private" ? [x.m.AuthorParticipantId!.Value, x.m.RecipientParticipantId!.Value] : null
                });
        return db.Set<MeetingWelcome>().AsNoTracking().AsEnumerable()
            .Select(w => new SceneDelivery(w.Id, w.Room, w.Generation, w.Recipient, w.Epoch, SceneDeliveryPurpose.Notification, WelcomeGuide))
            .Concat(tasks).ToArray();
    }

    public IReadOnlyList<SceneWebEvent> PendingWebEvents()
    {
        using var db = database.Open();
        return (from e in db.Set<MeetingDispatch>() join m in db.MeetingMessages on e.MessageId equals m.ID
                where e.RoutingJson == null && !e.HandedOff && (e.Recipient == null || e.DesktopNotification || e.MemberTaskId != null) orderby m.Sequence select new { e, m }).AsEnumerable()
            .Select(x => x.e.MemberTaskId is Guid taskId
                ? x.e.TaskCompleted
                    ? SceneMemberTask.Complete(x.e.Id,x.e.Room,x.e.Generation,x.e.Recipient!.Value,taskId)
                    : SceneMemberTask.Register(x.e.Id,x.e.Room,x.e.Generation,x.e.Recipient!.Value,taskId)
                : x.e.DiscussionMode is string mode
                ? new SceneWebEvent(x.e.Id, x.e.Room, x.e.Generation, null, "discussion.changed", JsonSerializer.SerializeToElement(new { mode }))
                : x.e.DesktopNotification
                ? SceneReminder.Create(x.e.Id, x.e.Room, x.e.Generation, [x.e.Recipient!.Value], "room.chat.mentioned", JsonSerializer.SerializeToElement(new { }))
                : new SceneWebEvent(x.e.Id, x.e.Room, x.e.Generation,
                    x.m.Visibility == "private" ? [x.m.AuthorParticipantId!.Value, x.m.RecipientParticipantId!.Value] : null,
                    "message.appended", JsonSerializer.SerializeToElement(new { id = x.m.ID, content = x.m.Content }))).Concat(ResponseEvents(db)).ToArray();
    }

    public void Acknowledge(Guid eventId)
    {
        using var db = database.Open();
        if (db.Set<MessageResponse>().Where(r => r.ChangeId == eventId).ExecuteUpdate(s => s.SetProperty(r => r.Delivered, true)) > 0) return;
        if (db.Set<MeetingWelcome>().Where(w => w.Id == eventId).ExecuteDelete() > 0) return;
        db.Set<MeetingDispatch>().Where(e => e.Id == eventId).ExecuteUpdate(s => s.SetProperty(e => e.HandedOff, true));
    }

    public void Notify(SceneNotice notice)
    {
        if (notice.Kind is "memberJoined" or "enter" && notice.Agents.Count > 0)
        {
            using var welcomeDb = database.Open();
            foreach (var (recipient, epoch) in notice.Agents)
            {
                var key = System.Text.Encoding.UTF8.GetBytes($"{notice.Room:N}/{notice.Generation:N}/{recipient:N}/{epoch}");
                var id = new Guid(System.Security.Cryptography.SHA256.HashData(key).AsSpan(0, 16));
                if (!welcomeDb.Set<MeetingWelcome>().Any(item => item.Id == id))
                    welcomeDb.Add(new MeetingWelcome { Id = id, Room = notice.Room, Generation = notice.Generation, Recipient = recipient, Epoch = epoch });
            }
            welcomeDb.SaveChanges();
            OutboxChanged?.Invoke();
            return;
        }
        if (notice.Kind != "roomDeleted") return;
        using var db = database.Open();
        using var transaction = db.Database.BeginTransaction();
        db.Set<MessageResponse>().Where(r => r.Room == notice.Room).ExecuteDelete();
        db.Set<MeetingWelcome>().Where(w => w.Room == notice.Room).ExecuteDelete();
        db.Set<MeetingDispatch>().Where(e => e.Room == notice.Room).ExecuteDelete();
        db.Set<MeetingDiscussionChange>().Where(c => c.MeetingId == notice.Room).ExecuteDelete();
        db.MessageMentions.Where(m => m.MeetingId == notice.Room).ExecuteDelete();
        db.Set<ParticipantMessageView>().Where(v => v.MeetingId == notice.Room).ExecuteDelete();
        db.Set<ParticipantMessageCounter>().Where(c => c.MeetingId == notice.Room).ExecuteDelete();
        db.Set<MeetingAttachment>().Where(a => a.MeetingId == notice.Room).ExecuteDelete();
        db.MeetingMessages.Where(m => m.MeetingId == notice.Room).ExecuteDelete();
        transaction.Commit();
        files.DeleteMeetingAsync(notice.Room, CancellationToken.None).GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        if (database == null) return;
        using var db = database.Open();
        Microsoft.Data.Sqlite.SqliteConnection.ClearPool((Microsoft.Data.Sqlite.SqliteConnection)db.Database.GetDbConnection());
    }
}
