using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>使用已经确定的发送者身份追加消息，并保存消息的可见范围与提及。</summary>
public interface IResolvedMessageAppendCore
{
    /// <summary>在给定的可见范围内追加消息并记录投递事实。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="author">发送者。</param>
    /// <param name="request">提交消息请求。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>已解析的消息追加消息结果。</returns>
    Task<ResolvedMessageAppendResult> AppendScopedAsync(Guid meetingId, ResolvedMessageAuthor author, SubmitMessageRequest request, CancellationToken ct = default)
    {
        if (request.Visibility is not (null or "public") || request.RecipientParticipantId.HasValue
            || request.ReplyToMessageId.HasValue || request.AttachmentIds?.Count > 0)
            throw new NotSupportedException("This implementation does not support scoped messages.");
        return AppendAsync(meetingId, author, request.Content, request.ClientSubmissionId, request.MentionCandidates, ct);
    }
    /// <summary>追加消息。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="author">发送者。</param>
    /// <param name="content">消息正文。</param>
    /// <param name="clientSubmissionId">客户端为本次提交分配的幂等标识。</param>
    /// <param name="mentionCandidates">提及候选项。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>已解析的消息追加消息结果。</returns>
    Task<ResolvedMessageAppendResult> AppendAsync(
        Guid meetingId, ResolvedMessageAuthor author, string content, Guid clientSubmissionId,
        IReadOnlyList<MentionCandidateDto>? mentionCandidates = null, CancellationToken cancellationToken = default);

    /// <summary>以已解析的 Agent 身份向会议追加消息。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="authorDisplayName">发送者显示名。</param>
    /// <param name="content">消息正文。</param>
    /// <param name="clientSubmissionId">客户端为本次提交分配的幂等标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>已解析的消息追加消息结果。</returns>
    Task<ResolvedMessageAppendResult> AppendAgentAsync(
        Guid meetingId,
        Guid participantId,
        string authorDisplayName,
        string content,
        Guid clientSubmissionId,
        CancellationToken cancellationToken = default);
}
