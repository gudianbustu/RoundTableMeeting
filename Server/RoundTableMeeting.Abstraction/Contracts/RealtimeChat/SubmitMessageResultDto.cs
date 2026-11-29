namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record SubmitMessageResultDto(MessageDto Message, bool Replayed);
