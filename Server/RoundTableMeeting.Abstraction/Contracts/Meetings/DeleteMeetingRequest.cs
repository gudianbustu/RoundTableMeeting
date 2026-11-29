namespace RoundTableMeeting.Abstraction.Contracts.Meetings;
/// <summary>调用方提交的删除会议请求参数。</summary>
/// <param name="ConfirmationName">用于确认删除的会议名称。</param>
/// <param name="OperationId">用于识别重复操作的标识。</param>
public sealed record DeleteMeetingRequest(string ConfirmationName, Guid OperationId);
