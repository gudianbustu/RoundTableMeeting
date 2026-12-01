namespace RoundTableMeeting.Domain.Exceptions;

/// <summary>会议消息访问权限异常。</summary>
/// <param name="code">代码。</param>
public sealed class MeetingMessageAccessException(string code) : Exception("Meeting message access was denied.")
{
    /// <summary>代码。</summary>
    public string Code { get; } = code;
}
