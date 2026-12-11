namespace RoundTableMeeting.Scene.Sdk;

/// <summary>场景按已授权的消息选择 Agent 接收对象和用途。</summary>
public interface ISceneChatDeliveryRule
{
    /// <summary>决定 Agent 投递。空集合表示本次无需通知。</summary>
    /// <param name="context">成员身份与房间上下文。</param>
    /// <param name="message">当前消息的授权路由信息。</param>
    /// <returns>收件人及用途。</returns>
    IReadOnlyList<ChatDeliveryTarget> RouteChat(SceneContext context, ChatRoutingMessage message);
}
