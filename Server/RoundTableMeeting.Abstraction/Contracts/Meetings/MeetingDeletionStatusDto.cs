namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

/// <summary>描述会议删除状态的数据。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="OperationId">用于识别重复操作的标识。</param>
/// <param name="Status">状态。</param>
/// <param name="StatusUrl">状态地址。</param>
public sealed record MeetingDeletionStatusDto(Guid MeetingId, Guid OperationId, string Status, string StatusUrl);
