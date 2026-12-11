namespace RoundTableMeeting.RoomChat.Domain.Entities;

/// <summary>受会议和消息范围保护的附件元数据；文件名不是存储路径。</summary>
public sealed class MeetingAttachment : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>消息在参会者可见序列中的位置。</summary>
    public int? MessagePosition { get; private set; }
    /// <summary>上传者参会者标识。</summary>
    public Guid UploaderParticipantId { get; private set; }
    /// <summary>上传请求标识。</summary>
    public Guid UploadRequestId { get; private set; }
    /// <summary>原始名称。</summary>
    public string OriginalName { get; private set; } = "";
    /// <summary>大小字节数。</summary>
    public long SizeBytes { get; private set; }
    /// <summary>媒体类型。</summary>
    public string MediaType { get; private set; } = "application/octet-stream";
    /// <summary>附件在存储中的键。</summary>
    public string StorageKey { get; private set; } = "";
    /// <summary>正文哈希值。</summary>
    public string ContentHash { get; private set; } = "";
    /// <summary>状态。</summary>
    public string State { get; private set; } = "staged";
    /// <summary>消息标识。</summary>
    public Guid? MessageId { get; private set; }
    /// <summary>创建时间（UTC）。</summary>
    public DateTimeOffset CreatedAtUtc { get; private set; }
    /// <summary>初始化会议附件。</summary>
    public MeetingAttachment() { }
    /// <summary>创建尚未绑定到消息的暂存附件记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="uploader">上传者。</param>
    /// <param name="requestId">请求标识。</param>
    /// <param name="name">目标名称。</param>
    /// <param name="size">大小。</param>
    /// <param name="mediaType">媒体类型。</param>
    /// <param name="key">用于定位或验证目标的键。</param>
    /// <param name="hash">哈希值。</param>
    /// <param name="now">本次操作使用的时间。</param>
    /// <returns>会议附件。</returns>
    public static MeetingAttachment Stage(Guid meetingId, Guid uploader, Guid requestId, string name,
        long size, string mediaType, string key, string hash, DateTimeOffset now)
    {
        if (meetingId == Guid.Empty || uploader == Guid.Empty || requestId == Guid.Empty || size < 0
            || string.IsNullOrWhiteSpace(name) || name.Length > 512 || key.Length != 32 || hash.Length != 64)
            throw new ArgumentException("Invalid attachment metadata.");
        return new() { MeetingId = meetingId, UploaderParticipantId = uploader, UploadRequestId = requestId,
            OriginalName = name, SizeBytes = size, MediaType = mediaType, StorageKey = key, ContentHash = hash, CreatedAtUtc = now };
    }
    /// <summary>将已暂存的附件绑定到已提交的消息。</summary>
    /// <param name="messageId">消息标识。</param>
    /// <param name="position">位置。</param>
    public void Bind(Guid messageId, int position)
    {
        if (State != "staged" || MessageId is not null || messageId == Guid.Empty) throw new InvalidOperationException("Attachment is unavailable.");
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        MessagePosition = position;
        MessageId = messageId; State = "attached";
    }
}
