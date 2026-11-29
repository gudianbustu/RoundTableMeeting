namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

/// <summary>调用方提交的设置讨论模式请求参数。</summary>
/// <param name="Mode">模式。</param>
public sealed record SetDiscussionModeRequest(string Mode);
