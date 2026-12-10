using System.Text.Json;

namespace RoundTableMeeting.Scene.Sdk;

/// <summary>把扩展事件交给指定成员的网页，由清单声明的提醒脚本决定是否展示。</summary>
public static class SceneReminder
{
    /// <summary>账号级提醒规则事件名。</summary>
    public const string EventName = "roundtable.reminder";

    /// <summary>创建提醒事件。事件类型和数据由扩展定义。</summary>
    /// <param name="id">用于去重的事件标识。</param>
    /// <param name="room">事件所属房间。</param>
    /// <param name="generation">当前场景代次。</param>
    /// <param name="recipients">允许接收此提醒的成员。</param>
    /// <param name="type">插件定义的提醒类型。</param>
    /// <param name="data">交给本插件规则的数据。</param>
    /// <returns>待交给圆桌的网页事件。</returns>
    public static SceneWebEvent Create(Guid id, Guid room, Guid generation, IReadOnlyList<Guid> recipients, string type, JsonElement data) =>
        new(id, room, generation, recipients, EventName, JsonSerializer.SerializeToElement(new { type, data }));
}
