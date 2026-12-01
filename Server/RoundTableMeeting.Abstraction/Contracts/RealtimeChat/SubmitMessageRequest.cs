namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>调用方提交的提交消息请求参数。</summary>
/// <param name="ClientSubmissionId">客户端为本次提交分配的幂等标识。</param>
/// <param name="Content">正文。</param>
/// <param name="MentionCandidates">提及候选项。</param>
/// <param name="Visibility">可见范围。</param>
/// <param name="RecipientParticipantId">接收者参会者标识。</param>
/// <param name="AttachmentIds">随消息提交的附件标识列表。</param>
/// <param name="ReplyToMessageId">被回复的消息标识。</param>
public sealed record SubmitMessageRequest(Guid ClientSubmissionId, string Content, IReadOnlyList<MentionCandidateDto>? MentionCandidates = null, string? Visibility = null, Guid? RecipientParticipantId = null, IReadOnlyList<Guid>? AttachmentIds = null, Guid? ReplyToMessageId = null)
{
    /// <summary>是否开始新的公开讨论话题。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool StartsPublicTopic { get; init; }
    /// <summary>保存完整正文的附件标识。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? OriginalTextAttachmentId { get; init; }
    /// <summary>提供正文的暂存草稿标识。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? SourceTextDraftId { get; init; }
    /// <summary>来源等待处理消息标识。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? SourcePendingMessageId { get; init; }
    /// <summary>来源接收者。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public McpRecipientSelector? SourceRecipient { get; init; }
}
