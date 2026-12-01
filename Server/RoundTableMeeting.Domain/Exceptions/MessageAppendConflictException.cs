namespace RoundTableMeeting.Domain.Exceptions;

/// <summary>消息追加消息操作与现有状态冲突异常。</summary>
public sealed class MessageAppendConflictException : Exception
{
    /// <summary>初始化消息追加消息操作与现有状态冲突异常。</summary>
    /// <param name="message">消息。</param>
    /// <param name="innerException">触发此异常的原始异常。</param>
    public MessageAppendConflictException(string message, Exception? innerException = null) : base(message, innerException) { }
}
