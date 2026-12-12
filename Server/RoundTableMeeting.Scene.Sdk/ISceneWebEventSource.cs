namespace RoundTableMeeting.Scene.Sdk;

/// <summary>需要向页面发事件的扩展实现此发件箱。宿主发送后通过 ISceneOutbox.Acknowledge 确认交接。</summary>
public interface ISceneWebEventSource : ISceneOutbox
{
    /// <summary>读取等待交接的网页事件。标识与扩展的其他发件箱事件共用唯一空间。</summary>
    /// <returns>未确认的场景网页事件。</returns>
    IReadOnlyList<SceneWebEvent> PendingWebEvents();
}
