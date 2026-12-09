using System.Text.Json;

namespace RoundTableMeeting.Scene.Sdk;

/// <summary>扩展通过发件箱登记和完成指定成员的业务待办。</summary>
public static class SceneMemberTask
{
    /// <summary>宿主处理的成员待办事件。</summary>
    public const string EventName = "roundtable.member-task";

    /// <summary>登记稳定编号的任务，重复登记仅计一次。</summary>
    /// <param name="eventId">发件箱交接标识。</param>
    /// <param name="room">目标房间。</param>
    /// <param name="generation">当前场景代次。</param>
    /// <param name="member">处理该事项的成员。</param>
    /// <param name="taskId">该成员的稳定任务编号。</param>
    /// <returns>待交给圆桌的登记或完成事件。</returns>
    public static SceneWebEvent Register(Guid eventId, Guid room, Guid generation, Guid member, Guid taskId) =>
        Create(eventId, room, generation, member, taskId, false);

    /// <summary>完成任务，延迟到达的登记不会重新打开它。</summary>
    /// <param name="eventId">发件箱交接标识。</param>
    /// <param name="room">目标房间。</param>
    /// <param name="generation">当前场景代次。</param>
    /// <param name="member">处理该事项的成员。</param>
    /// <param name="taskId">该成员的稳定任务编号。</param>
    /// <returns>待交给圆桌的登记或完成事件。</returns>
    public static SceneWebEvent Complete(Guid eventId, Guid room, Guid generation, Guid member, Guid taskId) =>
        Create(eventId, room, generation, member, taskId, true);

    private static SceneWebEvent Create(Guid eventId, Guid room, Guid generation, Guid member, Guid taskId, bool completed) =>
        new(eventId, room, generation, [member], EventName, JsonSerializer.SerializeToElement(new { taskId, completed }));
}
