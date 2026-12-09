using System.Text.Json;

namespace RoundTableMeeting.Scene.Sdk;

/// <summary>扩展交给当前房间场景页面的事件。</summary>
/// <param name="Id">用于交接确认的稳定事件标识。</param>
/// <param name="Room">目标房间。</param>
/// <param name="Generation">产生事件的场景代次。</param>
/// <param name="Recipients">接收成员标识。null 广播，空集合不投递。</param>
/// <param name="Name">由扩展定义的事件名。</param>
/// <param name="Payload">由扩展定义的事件内容。</param>
public sealed record SceneWebEvent(Guid Id, Guid Room, Guid Generation, IReadOnlyList<Guid>? Recipients, string Name, JsonElement Payload);
