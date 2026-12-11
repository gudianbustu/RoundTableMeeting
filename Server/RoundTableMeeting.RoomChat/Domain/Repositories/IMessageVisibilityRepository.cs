using RoundTableMeeting.RoomChat.Domain.Entities;
namespace RoundTableMeeting.RoomChat.Domain.Repositories;

/// <summary>按参会者自己的可见序号读取消息、统计未读活动和查询收件人。</summary>
public interface IMessageVisibilityRepository
{
    /// <summary>按会话统计参会者在给定可见序号区间内收到的消息。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="after">不含该位置的查询下界。</param>
    /// <param name="through">含该位置的查询上界。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>各会话收到的消息数量和最后一条消息的可见序号。</returns>
    Task<IReadOnlyList<VisibleConversationCount>> CountIncomingAsync(Guid meetingId, Guid participantId, long after, long through, CancellationToken ct);
    /// <summary>获取已分配给该参会者的最大可见序号。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>该参会者可见的最大序号；尚无记录时为零。</returns>
    Task<long> HighWatermarkAsync(Guid meetingId, Guid participantId, CancellationToken ct = default);
    /// <summary>查询指定消息是否处于参会者可见范围内。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="messageId">消息标识。</param>
    /// <param name="through">含该位置的查询上界。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含参会者可见序号的消息；不可见或不存在时为 null。</returns>
    Task<VisibleMessage?> FindAsync(Guid meetingId, Guid participantId, Guid messageId, long? through = null, CancellationToken ct = default);
    /// <summary>按会话范围和参会者可见序号分页读取消息。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="scope">查询或投递的会话范围。</param>
    /// <param name="peer">对端。</param>
    /// <param name="before">不含该位置的查询上界。</param>
    /// <param name="after">不含该位置的查询下界。</param>
    /// <param name="through">含该位置的查询上界。</param>
    /// <param name="limit">最大返回条数。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="attachmentsOnly">附件列表仅。</param>
    /// <returns>可见消息列表。</returns>
    Task<IReadOnlyList<VisibleMessage>> PageAsync(Guid meetingId, Guid participantId, string scope, Guid? peer,
        long? before, long? after, long? through, int limit, CancellationToken ct = default, bool attachmentsOnly = false);
    /// <summary>查询消息对应的参会者可见记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="messageId">消息标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>参会者可见的一条消息及其可见序号列表。</returns>
    Task<IReadOnlyList<ParticipantMessageView>> RecipientsAsync(Guid meetingId, Guid messageId, CancellationToken ct = default);
}
