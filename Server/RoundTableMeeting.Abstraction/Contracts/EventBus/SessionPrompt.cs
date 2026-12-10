using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>服务端指引和获准读取的消息正文分别传递。</summary>
/// <param name="Purpose">会话处理要求。</param>
/// <param name="Guide">由服务端生成的操作指引。</param>
public sealed record SessionPrompt(string Purpose, string Guide)
{
    /// <summary>事件发生时的场景数据。</summary>
    public string? SceneDataJson { get; init; }
}
