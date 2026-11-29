namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record McpRecipientSelector(string? RequestedName, Guid? CurrentlyResolvedId);
