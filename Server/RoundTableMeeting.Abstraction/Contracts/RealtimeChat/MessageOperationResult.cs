namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>消息操作结果。</summary>
/// <typeparam name="T">操作返回的数据类型。</typeparam>
/// <param name="Status">状态。</param>
/// <param name="Data">业务数据。</param>
/// <param name="Errors">错误列表。</param>
public sealed record MessageOperationResult<T>(MessageOperationStatus Status, T? Data = default, IReadOnlyDictionary<string,string[]>? Errors = null);
