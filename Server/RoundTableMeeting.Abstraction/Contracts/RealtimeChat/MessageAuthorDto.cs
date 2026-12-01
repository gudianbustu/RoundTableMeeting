namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述消息发送者的数据。</summary>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="Kind">类别。</param>
/// <param name="DisplayName">显示名。</param>
public sealed record MessageAuthorDto(Guid? ParticipantId, MessageAuthorKind Kind, string DisplayName)
{
    /// <summary>头像地址。</summary>
    public string? AvatarUrl { get; init; }
    /// <summary>头像颜色槽位。</summary>
    public int? AvatarColorSlot { get; init; }
}
