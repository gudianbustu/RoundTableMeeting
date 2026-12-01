using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>向会议追加真人消息或系统消息并返回写入结果。</summary>
public interface IMessageAppendService
{
    /// <summary>校验并保存真人参会者提交的会议消息。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="request">提交消息请求。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的消息。</returns>
    Task<MessageOperationResult<MessageDto>> AppendHumanAsync(Guid meetingId, SubmitMessageRequest request, CancellationToken cancellationToken = default);
    /// <summary>将系统消息追加到会议记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="submission">提交。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的消息。</returns>
    Task<MessageOperationResult<MessageDto>> AppendSystemAsync(Guid meetingId, SystemMessageSubmission submission, CancellationToken cancellationToken = default);
}
