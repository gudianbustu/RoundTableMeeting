using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Domain.Repositories;

/// <summary>查询讨论模式和轮次，并判断消息在讨论中的归属。</summary>
public interface IMeetingDiscussionRepository
{
    /// <summary>取得模式投递引用的已提交变更。</summary>
    /// <param name="meetingId">当前授权会议。</param>
    /// <param name="changeId">生效边界记录标识。</param>
    /// <param name="ct">取消信号。</param>
    /// <returns>对应的模式和生效位置。</returns>
    Task<MeetingDiscussionChange?> FindChangeAsync(Guid meetingId, Guid changeId, CancellationToken ct);

    /// <summary>在模式切换事务内撤销切换位置之前尚未完成的自由讨论待办。</summary>
    /// <param name="meetingId">所属会议。</param>
    /// <param name="sequence">点名模式的生效序号。</param>
    /// <param name="ct">取消信号。</param>
    Task CancelOptionalRepliesAsync(Guid meetingId, long sequence, CancellationToken ct);

    /// <summary>查询消息所属的讨论轮次。</summary>
    /// <param name="messageId">消息标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>消息在自由讨论中的话题和轮次归属；没有匹配结果时为 null。</returns>
    Task<MeetingDiscussionTurn?> FindTurnAsync(Guid messageId, CancellationToken ct);
    /// <summary>根据当时的讨论模式、消息作者、提及和回复关系确定讨论轮次。</summary>
    /// <param name="message">消息。</param>
    /// <param name="mentioned">消息是否包含提及。</param>
    /// <param name="startsPublicTopic">是否开启新的公开话题。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="groupMention">消息是否包含群体提及。</param>
    /// <returns>消息所属的轮次；不参与自由讨论轮次时为 null。</returns>
    Task<MeetingDiscussionTurn?> ClassifyAsync(MeetingMessage message, bool mentioned, bool startsPublicTopic, CancellationToken ct, bool groupMention = false);
    /// <summary>查询参会者收件箱的起始位置。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>持久化的起始序号；没有记录时为零。</returns>
    Task<long> InboxStartAsync(Guid meetingId, Guid participantId, CancellationToken ct);
    /// <summary>检查讨论在指定序号处是否中断。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="sequence">序号。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>讨论在该序号处被中断时为 true。</returns>
    Task<bool> WasInterruptedAsync(Guid meetingId, long sequence, CancellationToken ct);
    /// <summary>检查指定消息序号处会议是否采用自由讨论模式。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="throughSequence">截止序号（含）。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>该序号处已启用自由讨论时为 true。</returns>
    Task<bool> IsFreeAsync(Guid meetingId, long throughSequence, CancellationToken ct);
}
