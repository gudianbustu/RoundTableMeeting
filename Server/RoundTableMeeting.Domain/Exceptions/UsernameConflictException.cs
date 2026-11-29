namespace RoundTableMeeting.Domain.Exceptions;

/// <summary>
/// 表示规范化用户名已经被其他账号使用。
/// </summary>
public sealed class UsernameConflictException : Exception
{
    /// <summary>初始化用户名已被其他账号使用异常。</summary>
    /// <param name="message">消息。</param>
    /// <param name="innerException">触发此异常的原始异常。</param>
    public UsernameConflictException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
