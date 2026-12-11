namespace RoundTableMeeting.Scene.Sdk;

/// <summary>一位 Agent 的投递用途与可跳过状态。</summary>
/// <param name="Recipient">收件成员。</param>
/// <param name="Purpose">通知用途。</param>
/// <param name="Optional">是否允许跳过。</param>
public sealed record ChatDeliveryTarget(Guid Recipient, SceneDeliveryPurpose Purpose, bool Optional = false)
{
    /// <summary>场景给这位接收者的附加处理指引。</summary>
    public string? Guide { get; init; }
}
