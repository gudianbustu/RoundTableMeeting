namespace RoundTableMeeting.RoomChat.Domain.Enums;

/// <summary>消息发送者类别的取值。</summary>
public enum MessageAuthorKind {
    /// <summary>真人。</summary>
    Human,
    /// <summary>消息由 Agent 发送。</summary>
    Agent,
    /// <summary>系统。</summary>
    System }
