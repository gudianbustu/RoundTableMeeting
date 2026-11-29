namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述参会者在线状态的数据。</summary>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="State">状态。</param>
/// <param name="ChangedAt">状态最近变化的时间。</param>
public sealed record ParticipantPresenceDto(Guid ParticipantId, string State, DateTimeOffset ChangedAt);
