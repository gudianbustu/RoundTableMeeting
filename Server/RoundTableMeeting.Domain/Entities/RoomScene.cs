namespace RoundTableMeeting.Domain.Entities;

/// <summary>房间当前选择的场景及本次切换标识。</summary>
public sealed class RoomScene
{
    /// <summary>房间主键。</summary>
    public Guid MeetingId { get; init; }
    /// <summary>激活的扩展。</summary>
    public string? ExtensionId { get; set; }
    /// <summary>每次切换重新生成，阻止旧视图和工具调用。</summary>
    public Guid Generation { get; set; }
}
