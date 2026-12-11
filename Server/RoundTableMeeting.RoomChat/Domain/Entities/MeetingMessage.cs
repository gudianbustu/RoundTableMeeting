using System.Text;
using RoundTableMeeting.RoomChat.Domain.Enums;

namespace RoundTableMeeting.RoomChat.Domain.Entities;

/// <summary>会议消息。</summary>
public sealed class MeetingMessage : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>序号。</summary>
    public long Sequence { get; private set; }
    /// <summary>发送者参会者标识。</summary>
    public Guid? AuthorParticipantId { get; private set; }
    /// <summary>发送者类别。</summary>
    public MessageAuthorKind AuthorKind { get; private set; }
    /// <summary>发送者显示名。</summary>
    public string AuthorDisplayName { get; private set; } = string.Empty;
    /// <summary>正文。</summary>
    public string Content { get; private set; } = string.Empty;
    /// <summary>客户端为本次提交分配的幂等标识。</summary>
    public Guid ClientSubmissionId { get; private set; }
    /// <summary>可见范围。</summary>
    public string Visibility { get; private set; } = "public";
    /// <summary>接收者参会者标识。</summary>
    public Guid? RecipientParticipantId { get; private set; }
    /// <summary>被回复的消息标识。</summary>
    public Guid? ReplyToMessageId { get; private set; }
    /// <summary>载荷指纹。</summary>
    public string PayloadFingerprint { get; private set; } = "";
    /// <summary>创建时间（UTC）。</summary>
    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>初始化会议消息。</summary>
    public MeetingMessage() { }

    private MeetingMessage(Guid meetingId, long sequence, Guid? authorParticipantId, MessageAuthorKind authorKind,
        string authorDisplayName, string content, Guid clientSubmissionId, DateTimeOffset createdAtUtc)
    {
        if (meetingId == Guid.Empty) throw new ArgumentException("Meeting is required.", nameof(meetingId));
        if (sequence is < 1 or > 9_007_199_254_740_991) throw new ArgumentOutOfRangeException(nameof(sequence));
        if (clientSubmissionId == Guid.Empty) throw new ArgumentException("Submission is required.", nameof(clientSubmissionId));
        if (authorKind is MessageAuthorKind.Human or MessageAuthorKind.Agent && (!authorParticipantId.HasValue || authorParticipantId == Guid.Empty)) throw new ArgumentException("Participant author is required.", nameof(authorParticipantId));
        if (authorKind == MessageAuthorKind.System && authorParticipantId.HasValue) throw new ArgumentException("System messages cannot have a participant author.", nameof(authorParticipantId));
        MeetingId = meetingId; Sequence = sequence; AuthorParticipantId = authorParticipantId; AuthorKind = authorKind;
        AuthorDisplayName = NormalizeDisplayName(authorDisplayName);
        Content = NormalizeContent(content);
        ClientSubmissionId = clientSubmissionId; CreatedAtUtc = createdAtUtc;
    }

    /// <summary>创建参会者发送的消息记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="sequence">序号。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="authorKind">发送者类别。</param>
    /// <param name="authorDisplayName">发送者显示名。</param>
    /// <param name="content">消息正文。</param>
    /// <param name="clientSubmissionId">客户端为本次提交分配的幂等标识。</param>
    /// <param name="createdAtUtc">创建时间（UTC）。</param>
    /// <returns>会议消息。</returns>
    public static MeetingMessage CreateParticipant(Guid meetingId, long sequence, Guid participantId, MessageAuthorKind authorKind, string authorDisplayName, string content, Guid clientSubmissionId, DateTimeOffset createdAtUtc)
        => new(meetingId, sequence, participantId, authorKind is MessageAuthorKind.Human or MessageAuthorKind.Agent ? authorKind : throw new ArgumentException("Invalid participant author kind.", nameof(authorKind)), authorDisplayName, content, clientSubmissionId, createdAtUtc);

    /// <summary>创建系统消息。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="sequence">序号。</param>
    /// <param name="authorDisplayName">发送者显示名。</param>
    /// <param name="content">消息正文。</param>
    /// <param name="clientSubmissionId">客户端为本次提交分配的幂等标识。</param>
    /// <param name="createdAtUtc">创建时间（UTC）。</param>
    /// <returns>会议消息。</returns>
    public static MeetingMessage CreateSystem(Guid meetingId, long sequence, string authorDisplayName, string content, Guid clientSubmissionId, DateTimeOffset createdAtUtc)
        => new(meetingId, sequence, null, MessageAuthorKind.System, authorDisplayName, content, clientSubmissionId, createdAtUtc);

    /// <summary>校验并规范化消息正文。</summary>
    /// <param name="value">需要规范化的正文。</param>
    /// <returns>规范化后的正文。</returns>
    public static string NormalizeContent(string? value)
    {
        return value ?? string.Empty;
    }

    /// <summary>保存完整正文的附件标识。</summary>
    public Guid? OriginalTextAttachmentId { get; private set; }

    /// <summary>关联保存原始正文的附件。</summary>
    /// <param name="attachmentId">附件标识。</param>
    public void SetOriginalText(Guid attachmentId) => OriginalTextAttachmentId = attachmentId;

    /// <summary>设置消息的可见范围和接收者。</summary>
    /// <param name="visibility">可见范围。</param>
    /// <param name="recipient">接收者。</param>
    /// <param name="replyTo">回复目标。</param>
    /// <param name="fingerprint">指纹。</param>
    public void SetScope(string visibility, Guid? recipient, Guid? replyTo, string fingerprint)
    {
        if (visibility is not ("public" or "private") || visibility == "public" && recipient is not null
            || visibility == "private" && (AuthorKind == MessageAuthorKind.System || recipient is null || recipient == Guid.Empty || recipient == AuthorParticipantId))
            throw new ArgumentException("Invalid message scope.");
        Visibility = visibility; RecipientParticipantId = recipient; ReplyToMessageId = replyTo; PayloadFingerprint = fingerprint;
    }

    /// <summary>检查正文长度是否在允许范围内。</summary>
    /// <param name="content">消息正文。</param>
    /// <param name="maxLength">最大长度。</param>
    public static void ValidateContentLength(string content, int maxLength)
    {
        if (maxLength < 1 || content.Length > maxLength) throw new ArgumentException("Message content length is invalid.", nameof(content));
    }

    private static string NormalizeDisplayName(string? value)
    {
        var normalized = (value ?? string.Empty).Normalize(NormalizationForm.FormC).Trim();
        if (normalized.Length == 0 || normalized.Length > 128) throw new ArgumentException("Author display name is invalid.", nameof(value));
        return normalized;
    }
}
