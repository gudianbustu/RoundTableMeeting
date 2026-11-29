using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Repositories;
namespace RoundTableMeeting.Application.RealtimeChat;
/// <summary>可见消息映射器。</summary>
/// <param name="messages">消息仓储。</param>
/// <param name="attachments">会议附件仓储。</param>
/// <param name="participants">会议中的参会身份及成员状态仓储。</param>
/// <param name="discussion">会议讨论仓储。</param>
/// <param name="avatars">头像仓储；没有匹配结果时为 null。</param>
public sealed class VisibleMessageMapper(IMessageRepository messages, IMeetingAttachmentRepository attachments, IMeetingParticipantRepository participants, IMeetingDiscussionRepository discussion, IAvatarRepository? avatars = null) : IScopedDependency<VisibleMessageMapper>
{
    /// <summary>将可见消息记录转换为返回给参会者的消息详情。</summary>
    /// <param name="row">数据行。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含正文和相关显示信息的消息详情。</returns>
    public async Task<MessageDto> MapAsync(VisibleMessage row, CancellationToken ct = default)
    {
        var m = row.Message;
        var mentions = await messages.ListMentionsAsync(m.MeetingId, m.ID, ct);
        var files = await attachments.ForMessageAsync(m.MeetingId, m.ID, ct);
        var recipient = m.RecipientParticipantId is Guid id ? (await participants.ListAsync(m.MeetingId, ct)).SingleOrDefault(p => p.ID == id) : null;
        var turn = m.Visibility == "public" ? await discussion.FindTurnAsync(m.ID, ct) : null;
        var interrupted = turn?.Optional == true && await discussion.WasInterruptedAsync(m.MeetingId, turn.Sequence, ct);
        var avatar = avatars is not null && m.AuthorParticipantId is Guid author ? await avatars.GetParticipantAsync(m.MeetingId, author, ct) : null;
        return new(m.ID, m.MeetingId, row.Sequence, new(m.AuthorParticipantId, (MessageAuthorKind)(int)m.AuthorKind, row.CurrentAuthorName ?? m.AuthorDisplayName) { AvatarUrl = avatar?.Url, AvatarColorSlot = avatar?.ColorSlot }, m.Content,
            mentions.Select(x => new MessageMentionDto(x.TargetParticipantId, x.TargetDisplayName, x.StartOffset, x.Length) { IsGroup = x.IsGroup }).ToArray(), m.CreatedAtUtc)
        { OriginalTextAttachmentId = m.OriginalTextAttachmentId, DiscussionTopicId = turn?.TopicId, OptionalAgentResponse = turn?.Optional == true && !interrupted, DiscussionInterrupted = interrupted,
            Visibility = m.Visibility, Recipient = recipient is null ? null : new(recipient.ID, recipient.DisplayName),
            Attachments = files.Select(x => new AttachmentDto(x.ID, x.OriginalName, x.SizeBytes, x.MediaType, x.State)).ToArray(), ReplyToMessageId = m.ReplyToMessageId };
    }
}
