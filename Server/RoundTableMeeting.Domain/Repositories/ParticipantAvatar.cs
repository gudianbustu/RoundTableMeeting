namespace RoundTableMeeting.Domain.Repositories;

/// <summary>参会者头像。</summary>
/// <param name="Url">地址。</param>
/// <param name="ColorSlot">颜色槽位。</param>
public sealed record ParticipantAvatar(string Url, int ColorSlot);
