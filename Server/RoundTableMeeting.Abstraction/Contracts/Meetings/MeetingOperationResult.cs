using RoundTableMeeting.Abstraction.Enums;
namespace RoundTableMeeting.Abstraction.Contracts.Meetings;
/// <summary>会议操作结果。</summary>
/// <typeparam name="T">操作返回的数据类型。</typeparam>
/// <param name="Status">状态。</param>
/// <param name="Data">业务数据。</param>
/// <param name="Errors">错误列表。</param>
/// <param name="IsCreated">是否为记录已创建。</param>
public sealed record MeetingOperationResult<T>(MeetingOperationStatus Status, T? Data = default, IReadOnlyDictionary<string,string[]>? Errors = null, bool IsCreated = false);
