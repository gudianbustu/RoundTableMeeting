namespace RoundTableMeeting.Domain.Repositories;

/// <summary>一个稳定会话投递以及该身份获准查看的消息行。</summary>
/// <param name="EventId">待办事件标识。</param>
/// <param name="Purpose">原投递用途。</param>
/// <param name="Guide">原投递指引。</param>
public sealed record SessionInboxItem(Guid EventId, string Purpose, string Guide)
{
    /// <summary>事件发生时的场景数据。</summary>
    public string? SceneDataJson { get; init; }
}
