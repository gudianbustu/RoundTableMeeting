namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>系统消息提交。</summary>
/// <param name="Code">代码。</param>
/// <param name="OccurrenceKey">标识同一次事件的键。</param>
/// <param name="AuthorDisplayName">发送者显示名。</param>
/// <param name="Content">正文。</param>
public sealed record SystemMessageSubmission(string Code, string OccurrenceKey, string AuthorDisplayName, string Content);
