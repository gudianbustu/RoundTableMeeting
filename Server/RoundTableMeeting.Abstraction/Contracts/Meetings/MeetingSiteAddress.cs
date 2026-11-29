namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

/// <summary>用于构造跨站会议入口的公开站点地址。</summary>
/// <param name="PublicUrl">公开访问地址。</param>
public sealed record MeetingSiteAddress(string? PublicUrl);
