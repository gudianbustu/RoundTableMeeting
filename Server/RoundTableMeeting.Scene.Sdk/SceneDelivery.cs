namespace RoundTableMeeting.Scene.Sdk;

/// <summary>等待交接给圆桌的事件。</summary>
/// <param name="Id">稳定事件标识。</param>
/// <param name="Room">房间标识。</param>
/// <param name="Generation">场景代次。</param>
/// <param name="Recipient">收件成员。</param>
/// <param name="Epoch">收件成员的离场代次。</param>
/// <param name="Purpose">接收方按通知或任务处理。</param>
/// <param name="Guide">交给收件人的指引。</param>
public sealed record SceneDelivery(Guid Id, Guid Room, Guid Generation, Guid Recipient, long Epoch, SceneDeliveryPurpose Purpose, string Guide)
{
    /// <summary>指定后仅撤回本场景中该成员的原行动待办。Id 仍是本条撤回记录的独立回执标识。</summary>
    public Guid? WithdrawActionId { get; init; }

    /// <summary>事件发生时的结构化场景数据。</summary>
    public System.Text.Json.JsonElement? SceneData { get; init; }

    /// <summary>活动可见成员。null 表示房间公开，默认仅收件人可见。</summary>
    public IReadOnlyList<Guid>? ActivityRecipients { get; init; } = [Recipient];
}
