namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

/// <summary>把会议移至目标会议之前或之后。</summary>
/// <param name="TargetId">参照会议。</param>
/// <param name="After">是否排在参照会议之后。</param>
public sealed record MoveMeetingRequest(Guid TargetId, bool After);
