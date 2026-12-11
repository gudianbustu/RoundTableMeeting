using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using RoundTableMeeting.RoomChat.Domain.Entities;

namespace RoundTableMeeting.RoomChat.Domain.Repositories;

/// <summary>查询会议消息的顺序、幂等提交记录及消息关联的提及。</summary>
public interface IMessageRepository
{
    /// <summary>批量查询一组消息的提及记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="messageIds">消息标识列表。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>消息正文中的参会者提及列表。</returns>
    Task<IReadOnlyList<MessageMention>> ListMentionsForMessagesAsync(Guid meetingId, IReadOnlyList<Guid> messageIds, CancellationToken cancellationToken = default);

	/// <summary>按会议、参会者和客户端提交标识查找消息。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="participantId">参会者标识。</param>
	/// <param name="submissionId">提交标识。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>会议消息；没有匹配结果时为 null。</returns>
	Task<MeetingMessage?> FindBySubmissionAsync(Guid meetingId, Guid participantId, Guid submissionId, CancellationToken cancellationToken = default(CancellationToken));

	/// <summary>按会议和提交标识查找系统消息。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="submissionId">提交标识。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>会议消息；没有匹配结果时为 null。</returns>
	Task<MeetingMessage?> FindSystemBySubmissionAsync(Guid meetingId, Guid submissionId, CancellationToken cancellationToken = default(CancellationToken));

	/// <summary>获取会议下一条消息可用的序号。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>会议下一条消息使用的序号。</returns>
	Task<long> GetNextSequenceAsync(Guid meetingId, CancellationToken cancellationToken = default(CancellationToken));

	/// <summary>汇总会议消息的序号范围和数量。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>会议消息序号范围及数量。</returns>
	Task<MessageSequenceSummary> GetSequenceSummaryAsync(Guid meetingId, CancellationToken cancellationToken = default(CancellationToken));

	/// <summary>查询截至指定序号的消息。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="throughSequence">截止序号（含）。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>会议消息列表。</returns>
	Task<IReadOnlyList<MeetingMessage>> ListThroughSequenceAsync(Guid meetingId, long throughSequence, CancellationToken cancellationToken = default(CancellationToken));

	/// <summary>按会议序号边界和条数上限查询消息。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="before">不含该位置的查询上界。</param>
	/// <param name="after">不含该位置的查询下界。</param>
	/// <param name="through">含该位置的查询上界。</param>
	/// <param name="limit">最大返回条数。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>落在指定序号范围内的会议消息列表。</returns>
	Task<IReadOnlyList<MeetingMessage>> ListAsync(Guid meetingId, long? before, long? after, long? through, int limit, CancellationToken cancellationToken = default(CancellationToken));

	/// <summary>检查序号之前是否还有符合范围的消息。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="sequence">序号。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>指定范围内还有更早的消息时为 true。</returns>
	Task<bool> HasBeforeAsync(Guid meetingId, long sequence, CancellationToken cancellationToken = default(CancellationToken));

	/// <summary>检查序号之后是否还有符合范围的消息。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="sequence">序号。</param>
	/// <param name="through">含该位置的查询上界。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>指定范围内还有更晚的消息时为 true。</returns>
	Task<bool> HasAfterAsync(Guid meetingId, long sequence, long? through, CancellationToken cancellationToken = default(CancellationToken));

	/// <summary>在指定会议内按标识查找消息。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="id">消息的唯一标识。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>匹配的会议消息；不存在时为 null。</returns>
	Task<MeetingMessage?> FindByIdAsync(Guid meetingId, Guid id, CancellationToken cancellationToken = default(CancellationToken));

	/// <summary>查询大于起始序号且不超过截止序号的会议消息。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="afterSequence">起始序号（不含）。</param>
	/// <param name="throughSequence">截止序号（含）。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>指定半开区间内的消息列表。</returns>
	Task<IReadOnlyList<MeetingMessage>> ListAfterSequenceThroughAsync(Guid meetingId, long afterSequence, long throughSequence, CancellationToken cancellationToken = default(CancellationToken));

	/// <summary>查询指定消息的提及记录。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="messageId">消息标识。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>消息正文中的参会者提及列表。</returns>
	Task<IReadOnlyList<MessageMention>> ListMentionsAsync(Guid meetingId, Guid messageId, CancellationToken cancellationToken = default(CancellationToken));
}
