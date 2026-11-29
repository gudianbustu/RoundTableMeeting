using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>验证用户订阅会议实时消息的资格并返回订阅所需的访问上下文。</summary>
public interface IMeetingChatSubscriptionService {
    /// <summary>校验用户是否有权订阅该会议的实时消息。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="userId">用户标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>操作状态及成功时的会议聊天订阅访问权限。</returns>
    Task<MessageOperationResult<MeetingChatSubscriptionAccessDto>> AuthorizeAsync(Guid meetingId, Guid userId, CancellationToken cancellationToken = default); }
