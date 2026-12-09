using System.Text.Json;

namespace RoundTableMeeting.Scene.Sdk;

/// <summary>向指定房间成员的已登录网页发送桌面通知，目标房间由宿主绑定。</summary>
public static class SceneDesktopNotification
{
    /// <summary>宿主识别的桌面通知事件名。</summary>
    public const string EventName = "roundtable.desktop-notification";
    /// <summary>创建定向桌面通知请求。</summary>
    /// <param name="id">稳定的事件标识。</param>
    /// <param name="room">目标房间。</param>
    /// <param name="generation">场景代次。</param>
    /// <param name="recipients">收到提醒的参会成员。</param>
    /// <param name="title">通知标题。</param>
    /// <param name="body">通知正文。</param>
    /// <returns>可写入扩展网页发件箱的事件。</returns>
    public static SceneWebEvent Create(Guid id, Guid room, Guid generation, IReadOnlyList<Guid> recipients, string title, string body) =>
        new(id, room, generation, recipients, EventName, JsonSerializer.SerializeToElement(new { title, body }));
}
