namespace RoundTableMeeting.Scene.Sdk;

/// <summary>使用会议群体点名和讨论模式的场景。</summary>
public interface ISceneMeetingDiscussion : ISceneChatDeliveryRule
{
    /// <summary>由场景核验模式变更权限和输入，生成对应的公屏说明。</summary>
    /// <param name="context">当前操作者的授权上下文。</param>
    /// <param name="mode">请求的讨论模式。</param>
    /// <returns>是否自由讨论，以及变更后写入的系统消息。</returns>
    (bool Free, string Notice) ChangeMode(SceneContext context, string? mode);

    /// <summary>生成当前任务可执行的回复指引。</summary>
    /// <param name="task">待办标识。</param>
    /// <param name="optional">是否可跳过。</param>
    /// <returns>当前接收人可见的指引。</returns>
    string ReplyGuide(Guid task, bool optional);
}
