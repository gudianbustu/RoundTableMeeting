namespace RoundTableMeeting.Scene.Sdk;

/// <summary>消息提交前由场景追加发送限制。拒绝时抛出包含成员可见原因的异常。</summary>
public interface ISceneChatSendRule
{
    /// <summary>核验当前阶段是否允许发送到指定会话。</summary>
    /// <param name="context">成员身份与房间上下文。</param>
    /// <param name="privateRecipient">私聊收件人，公屏为空。</param>
    void ValidateChatSend(SceneContext context, Guid? privateRecipient);
}
