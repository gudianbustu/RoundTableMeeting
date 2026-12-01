namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

/// <summary>调用方提交的离开会议请求参数。</summary>
/// <param name="OperationId">用于识别重复操作的标识。</param>
public sealed record LeaveMeetingRequest(Guid OperationId);
