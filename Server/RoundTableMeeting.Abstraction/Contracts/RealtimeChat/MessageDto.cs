namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record MessageDto(Guid MessageId, Guid MeetingId, long Sequence, MessageAuthorDto Author, string Content, IReadOnlyList<MessageMentionDto> Mentions, DateTimeOffset CreatedAt)
{
    public string Visibility { get; init; } = "public";
    public MessageRecipientDto? Recipient { get; init; }
    public IReadOnlyList<AttachmentDto> Attachments { get; init; } = [];
    public Guid? ReplyToMessageId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? DiscussionTopicId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool DiscussionInterrupted { get; init; }
    public bool OptionalAgentResponse { get; init; }
    public Guid? OriginalTextAttachmentId { get; init; }
    public bool IsForAgent(Guid participantId)
    {
        if (Author.ParticipantId == participantId || Author.Kind == MessageAuthorKind.System) return false;
        if (Visibility == "private") return Recipient?.ParticipantId == participantId;
        if (DiscussionInterrupted) return false;
        return OptionalAgentResponse && Mentions.Count == 0 || Mentions.Any(m => m.ParticipantId == participantId);
    }
    public string OffsetUnit => "utf16";
}
