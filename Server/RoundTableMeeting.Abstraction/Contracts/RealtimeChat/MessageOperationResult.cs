namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record MessageOperationResult<T>(MessageOperationStatus Status, T? Data = default, IReadOnlyDictionary<string,string[]>? Errors = null);
