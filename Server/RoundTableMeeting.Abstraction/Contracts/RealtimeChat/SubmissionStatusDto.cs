namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述提交状态的数据。</summary>
/// <param name="Status">状态。</param>
/// <param name="Message">消息。</param>
public sealed record SubmissionStatusDto(string Status, MessageDto? Message);
