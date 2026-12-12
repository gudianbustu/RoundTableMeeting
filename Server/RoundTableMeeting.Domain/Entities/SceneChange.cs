namespace RoundTableMeeting.Domain.Entities;

/// <summary>按提交顺序交接给独立场景库的通知，不随房间删除而级联删除。</summary>
public sealed class SceneChange
{
    /// <summary>交接顺序。</summary>
    public long Position { get; set; }

    /// <summary>变更所属房间。</summary>
    public Guid Room { get; init; }

    /// <summary>接收扩展标识，空值代表共享聊天。</summary>
    public string? ExtensionId { get; init; }

    /// <summary>事务内固定的场景通知。</summary>
    public required string Payload { get; init; }
}
