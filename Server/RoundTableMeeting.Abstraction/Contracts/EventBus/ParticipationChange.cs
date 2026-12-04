namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>成员状态更新的目标。</summary>
/// <param name="ParticipantId">发生变化的参会者。</param>
public sealed record ParticipationChange(Guid ParticipantId)
{
    /// <summary>受理中的控制请求及其可供重试的标识。</summary>
    public Guid? RequestId { get; init; }
    /// <summary>受理的操作。</summary>
    public string? Action { get; init; }
    /// <summary>控制请求的当前状态。</summary>
    public string? State { get; init; }
}
