namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record SubmitMessageRequest(Guid ClientSubmissionId, string Content, IReadOnlyList<MentionCandidateDto>? MentionCandidates = null, string? Visibility = null, Guid? RecipientParticipantId = null, IReadOnlyList<Guid>? AttachmentIds = null, Guid? ReplyToMessageId = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool StartsPublicTopic { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? OriginalTextAttachmentId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? SourceTextDraftId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? SourcePendingMessageId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public McpRecipientSelector? SourceRecipient { get; init; }
}
