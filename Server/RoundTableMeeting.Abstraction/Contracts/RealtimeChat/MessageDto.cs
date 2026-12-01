namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述消息的数据。</summary>
/// <param name="MessageId">消息标识。</param>
/// <param name="MeetingId">会议标识。</param>
/// <param name="Sequence">序号。</param>
/// <param name="Author">发送者。</param>
/// <param name="Content">正文。</param>
/// <param name="Mentions">提及记录。</param>
/// <param name="CreatedAt">记录已创建时间。</param>
public sealed record MessageDto(Guid MessageId, Guid MeetingId, long Sequence, MessageAuthorDto Author, string Content, IReadOnlyList<MessageMentionDto> Mentions, DateTimeOffset CreatedAt)
{
    /// <summary>可见范围。</summary>
    public string Visibility { get; init; } = "public";
    /// <summary>接收者。</summary>
    public MessageRecipientDto? Recipient { get; init; }
    /// <summary>附件列表。</summary>
    public IReadOnlyList<AttachmentDto> Attachments { get; init; } = [];
    /// <summary>被回复的消息标识。</summary>
    public Guid? ReplyToMessageId { get; init; }
    /// <summary>讨论话题标识。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? DiscussionTopicId { get; init; }
    /// <summary>本轮讨论是否中断。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool DiscussionInterrupted { get; init; }
    /// <summary>是否允许 Agent 自行决定是否回复。</summary>
    public bool OptionalAgentResponse { get; init; }
    /// <summary>保存完整正文的附件标识。</summary>
    public Guid? OriginalTextAttachmentId { get; init; }
    /// <summary>判断记录是否属于指定 Agent。</summary>
    /// <param name="participantId">参会者标识。</param>
    /// <returns>记录属于指定 Agent时为 true。</returns>
    public bool IsForAgent(Guid participantId)
    {
        if (Author.ParticipantId == participantId || Author.Kind == MessageAuthorKind.System) return false;
        if (Visibility == "private") return Recipient?.ParticipantId == participantId;
        if (DiscussionInterrupted) return false;
        return OptionalAgentResponse && Mentions.Count == 0 || Mentions.Any(m => m.ParticipantId == participantId);
    }
    /// <summary>正文偏移量采用的计量单位。</summary>
    public string OffsetUnit => "utf16";
}
