namespace RoundTableMeeting.Domain.Entities;

/// <summary>消息在自由讨论中的话题和轮次归属。</summary>
public sealed class MeetingDiscussionTurn : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>话题标识。</summary>
    public Guid TopicId { get; private set; }
    /// <summary>序号。</summary>
    public long Sequence { get; private set; }
    /// <summary>可选。</summary>
    public bool Optional { get; private set; }

    /// <summary>创建记录。</summary>
    /// <param name="message">消息。</param>
    /// <param name="topicId">话题标识。</param>
    /// <param name="optional">可选。</param>
    /// <returns>消息在自由讨论中的话题和轮次归属。</returns>
    public static MeetingDiscussionTurn Create(MeetingMessage message, Guid topicId, bool optional)
        => new() { ID = message.ID, MeetingId = message.MeetingId, TopicId = topicId, Sequence = message.Sequence, Optional = optional };
}
