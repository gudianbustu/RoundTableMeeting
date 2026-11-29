using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>清理指定会议的消息及其关联数据。</summary>
public interface IMessageCleanupService {
    /// <summary>清理与指定会议关联的数据。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    Task DeleteForMeetingAsync(Guid meetingId, CancellationToken cancellationToken = default); }
