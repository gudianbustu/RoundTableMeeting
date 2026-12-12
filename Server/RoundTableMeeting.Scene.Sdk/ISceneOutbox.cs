namespace RoundTableMeeting.Scene.Sdk;

/// <summary>产生定向事件的场景同时提供未确认记录、提交唤醒和交接确认。</summary>
public interface ISceneOutbox
{
    /// <summary>事务提交后通知宿主重新读取待投递记录。</summary>
    event Action? OutboxChanged;

    /// <summary>读取等待宿主确认的定向事件。</summary>
    /// <returns>稳定标识的待交接事件。</returns>
    IReadOnlyList<SceneDelivery> Pending();

    /// <summary>确认已接收或已失效的投递。</summary>
    /// <param name="eventId">已处理的事件标识。</param>
    void Acknowledge(Guid eventId);
}
