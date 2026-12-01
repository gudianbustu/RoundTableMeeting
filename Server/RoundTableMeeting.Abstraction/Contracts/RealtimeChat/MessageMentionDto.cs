namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述消息正文中的参会者提及的数据。</summary>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="DisplayName">显示名。</param>
/// <param name="StartOffset">起始偏移量。</param>
/// <param name="Length">长度。</param>
public sealed record MessageMentionDto(Guid ParticipantId, string DisplayName, int StartOffset, int Length)
{
    /// <summary>是否为分组。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsGroup { get; init; }
}
