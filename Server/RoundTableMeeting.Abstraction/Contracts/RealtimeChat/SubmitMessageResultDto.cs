namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述提交消息结果的数据。</summary>
/// <param name="Message">消息。</param>
/// <param name="Replayed">是否为幂等重放。</param>
public sealed record SubmitMessageResultDto(MessageDto Message, bool Replayed);
