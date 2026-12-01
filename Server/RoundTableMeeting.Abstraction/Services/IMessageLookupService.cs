using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>核对当前参会者可见的单条消息及客户端提交结果。</summary>
public interface IMessageLookupService
{
    /// <summary>按消息标识读取当前参会者可见的消息。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="messageId">消息标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的消息。</returns>
    Task<MessageOperationResult<MessageDto>> GetMessageAsync(Guid meetingId, Guid messageId, CancellationToken ct = default);
    /// <summary>核对当前参会者的客户端提交是否已写入会议。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="submissionId">提交标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>操作状态和该次提交的确认信息。</returns>
    Task<MessageOperationResult<SubmissionStatusDto>> GetSubmissionAsync(Guid meetingId, Guid submissionId, CancellationToken ct = default);
}
