namespace RoundTableMeeting.Scene.Sdk;

/// <summary>供场景判定投递的消息上下文。</summary>
/// <param name="PrivateRecipient">私聊收件人。</param>
/// <param name="Mentions">点名对象。</param>
/// <param name="FreeDiscussion">是否自由讨论。</param>
/// <param name="GroupMention">是否有群体点名。</param>
public sealed record ChatRoutingMessage(Guid? PrivateRecipient, IReadOnlyList<Guid> Mentions, bool FreeDiscussion, bool GroupMention)
{
    /// <summary>已提交消息的稳定标识。</summary>
    public Guid MessageId { get; init; }

    /// <summary>发送者提交的消息正文或长文本摘要。</summary>
    public string Content { get; init; } = "";

    /// <summary>同一会话中被引用的消息。</summary>
    public Guid? ReplyToMessageId { get; init; }
}
