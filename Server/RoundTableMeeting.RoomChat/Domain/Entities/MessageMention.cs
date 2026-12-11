using System.Text;

namespace RoundTableMeeting.RoomChat.Domain.Entities;

/// <summary>消息正文中的参会者提及。</summary>
public sealed class MessageMention : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>消息标识。</summary>
    public Guid MessageId { get; private set; }
    /// <summary>目标参会者标识。</summary>
    public Guid TargetParticipantId { get; private set; }
    /// <summary>目标显示名。</summary>
    public string TargetDisplayName { get; private set; } = string.Empty;
    /// <summary>起始偏移量。</summary>
    public int StartOffset { get; private set; }
    /// <summary>长度。</summary>
    public int Length { get; private set; }
    /// <summary>是否为分组。</summary>
    public bool IsGroup { get; private set; }
    /// <summary>初始化消息正文中的参会者提及。</summary>
    public MessageMention() { }
    private MessageMention(Guid meetingId, Guid messageId, Guid targetParticipantId, string targetDisplayName, int startOffset, int length, bool isGroup)
    {
        if (meetingId == Guid.Empty || messageId == Guid.Empty || targetParticipantId == Guid.Empty) throw new ArgumentException("Mention identity is required.");
        if (startOffset < 0) throw new ArgumentOutOfRangeException(nameof(startOffset));
        if (length <= 1) throw new ArgumentOutOfRangeException(nameof(length));
        var normalizedDisplayName = (targetDisplayName ?? string.Empty).Normalize(NormalizationForm.FormC).Trim();
        if (normalizedDisplayName.Length is < 1 or > 128) throw new ArgumentException("Target display name is invalid.", nameof(targetDisplayName));
        MeetingId = meetingId; MessageId = messageId; TargetParticipantId = targetParticipantId;
        TargetDisplayName = normalizedDisplayName; StartOffset = startOffset; Length = length; IsGroup = isGroup;
    }
    /// <summary>创建记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="messageId">消息标识。</param>
    /// <param name="targetParticipantId">目标参会者标识。</param>
    /// <param name="targetDisplayName">目标显示名。</param>
    /// <param name="startOffset">起始偏移量。</param>
    /// <param name="length">长度。</param>
    /// <param name="isGroup">是否为分组。</param>
    /// <returns>消息正文中的参会者提及。</returns>
    public static MessageMention Create(Guid meetingId, Guid messageId, Guid targetParticipantId, string targetDisplayName, int startOffset, int length, bool isGroup = false)
        => new(meetingId, messageId, targetParticipantId, targetDisplayName, startOffset, length, isGroup);
}
