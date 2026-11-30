using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>已解析的消息追加消息结果。</summary>
/// <param name="MessageId">消息标识。</param>
/// <param name="MeetingId">会议标识。</param>
/// <param name="Sequence">序号。</param>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="AuthorDisplayName">发送者显示名。</param>
/// <param name="Content">正文。</param>
/// <param name="CreatedAtUtc">创建时间（UTC）。</param>
public sealed record ResolvedMessageAppendResult(
    Guid MessageId,
    Guid MeetingId,
    long Sequence,
    Guid? ParticipantId,
    string AuthorDisplayName,
    string Content,
    DateTimeOffset CreatedAtUtc) {
        /// <summary>是否为幂等重放。</summary>
        public bool Replayed { get; init; } }
