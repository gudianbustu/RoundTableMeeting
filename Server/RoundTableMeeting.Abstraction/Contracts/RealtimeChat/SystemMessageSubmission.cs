namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record SystemMessageSubmission(string Code, string OccurrenceKey, string AuthorDisplayName, string Content);
