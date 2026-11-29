namespace RoundTableMeeting.Domain.Exceptions;

/// <summary>会议加入会议时发生身份或连接冲突异常。</summary>
/// <param name="message">消息。</param>
/// <param name="innerException">触发此异常的原始异常。</param>
public sealed class MeetingJoinConflictException(string message, Exception? innerException = null) : Exception(message, innerException);
